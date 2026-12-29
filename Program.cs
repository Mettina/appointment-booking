using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddAuthentication(BearerTokenDefaults.AuthenticationScheme).AddBearerToken();
builder.Services.AddAuthorization();
builder.Services.AddSingleton<Store>();
// Lets requests send day names such as "Monday".
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();

var zone = TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa");
var hasher = new PasswordHasher<User>();

// ---------- Accounts ----------
app.MapPost("/auth/register", (RegisterDto dto, Store db) =>
{
    if (string.IsNullOrWhiteSpace(dto.Name) || string.IsNullOrWhiteSpace(dto.Email) || (dto.Password?.Length ?? 0) < 8)
        return Results.BadRequest("Name, email and a password of at least 8 characters are required.");
    if (dto.Role is not ("Customer" or "Provider"))
        return Results.BadRequest("Role must be Customer or Provider.");

    lock (db.Gate)
    {
        var email = dto.Email.Trim().ToLowerInvariant();
        if (db.Users.Any(u => u.Email == email)) return Results.Conflict("Email is already registered.");
        var user = new User { Id = Guid.NewGuid(), Name = dto.Name.Trim(), Email = email, Role = dto.Role };
        user.PasswordHash = hasher.HashPassword(user, dto.Password!);
        db.Users.Add(user);
        return Results.Ok(new { user.Id, user.Name, user.Role });
    }
});

app.MapPost("/auth/login", (LoginDto dto, Store db) =>
{
    User? user;
    lock (db.Gate) user = db.Users.FirstOrDefault(u => u.Email == dto.Email?.Trim().ToLowerInvariant());
    if (user is null || hasher.VerifyHashedPassword(user, user.PasswordHash, dto.Password ?? "") == PasswordVerificationResult.Failed)
        return Results.Unauthorized();

    var identity = new ClaimsIdentity(new[]
    {
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new Claim(ClaimTypes.Name, user.Name),
        new Claim(ClaimTypes.Role, user.Role)
    }, BearerTokenDefaults.AuthenticationScheme);

    return Results.SignIn(new ClaimsPrincipal(identity), authenticationScheme: BearerTokenDefaults.AuthenticationScheme);
});

app.MapGet("/auth/me", (ClaimsPrincipal me) => new
{
    Id = UserId(me),
    Name = me.Identity!.Name,
    Role = me.FindFirstValue(ClaimTypes.Role)
}).RequireAuthorization();

// ---------- Services ----------
app.MapGet("/services", (Store db) =>
{
    lock (db.Gate)
        return db.Services.Select(s => new
        {
            s.Id, s.Name, s.DurationMinutes, s.Price,
            Provider = db.Users.First(u => u.Id == s.ProviderId).Name
        }).ToList();
});

app.MapPost("/services", (ServiceDto dto, ClaimsPrincipal me, Store db) =>
{
    if (string.IsNullOrWhiteSpace(dto.Name) || dto.DurationMinutes is < 5 or > 480 || dto.Price < 0)
        return Results.BadRequest("Check the name, duration (5 to 480 minutes) and price.");
    var service = new Service(Guid.NewGuid(), UserId(me), dto.Name.Trim(), dto.DurationMinutes, dto.Price);
    lock (db.Gate) db.Services.Add(service);
    return Results.Ok(service);
}).RequireAuthorization(p => p.RequireRole("Provider"));

// ---------- Working hours ----------
app.MapPut("/hours", (List<HoursDto> hours, ClaimsPrincipal me, Store db) =>
{
    if (hours.Any(h => h.Start >= h.End) || hours.Select(h => h.Day).Distinct().Count() != hours.Count)
        return Results.BadRequest("Use one entry per day, with start before end.");
    lock (db.Gate) db.Hours[UserId(me)] = hours;
    return Results.NoContent();
}).RequireAuthorization(p => p.RequireRole("Provider"));

// ---------- Open slots ----------
app.MapGet("/services/{id:guid}/slots", (Guid id, DateOnly date, Store db) =>
{
    lock (db.Gate)
    {
        var service = db.Services.FirstOrDefault(s => s.Id == id);
        return service is null ? Results.NotFound() : Results.Ok(OpenSlots(db, service, date));
    }
});

// ---------- Appointments ----------
app.MapPost("/appointments", (BookDto dto, ClaimsPrincipal me, Store db) =>
{
    // One lock covers the check and the insert, so two people cannot take the same slot.
    lock (db.Gate)
    {
        var service = db.Services.FirstOrDefault(s => s.Id == dto.ServiceId);
        if (service is null) return Results.NotFound();

        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(dto.Start, zone).DateTime);
        if (!OpenSlots(db, service, date).Any(s => s == dto.Start))
            return Results.Conflict("That time is no longer available.");

        var appointment = new Appointment
        {
            Id = Guid.NewGuid(), ServiceId = service.Id, ProviderId = service.ProviderId,
            CustomerId = UserId(me), Start = dto.Start.ToUniversalTime(),
            End = dto.Start.ToUniversalTime().AddMinutes(service.DurationMinutes), Status = "Pending"
        };
        db.Appointments.Add(appointment);
        return Results.Ok(appointment);
    }
}).RequireAuthorization(p => p.RequireRole("Customer"));

app.MapGet("/appointments", (ClaimsPrincipal me, Store db) =>
{
    var id = UserId(me);
    lock (db.Gate)
        return db.Appointments
            .Where(a => a.CustomerId == id || a.ProviderId == id)
            .OrderBy(a => a.Start)
            .Select(a => new
            {
                a.Id, a.Start, a.End, a.Status,
                Service = db.Services.First(s => s.Id == a.ServiceId).Name,
                Customer = db.Users.First(u => u.Id == a.CustomerId).Name,
                Provider = db.Users.First(u => u.Id == a.ProviderId).Name
            }).ToList();
}).RequireAuthorization();

app.MapPost("/appointments/{id:guid}/confirm", (Guid id, ClaimsPrincipal me, Store db) =>
    ChangeStatus(db, id, a => a.ProviderId == UserId(me), "Confirmed", "Pending"))
    .RequireAuthorization(p => p.RequireRole("Provider"));

app.MapPost("/appointments/{id:guid}/reject", (Guid id, ClaimsPrincipal me, Store db) =>
    ChangeStatus(db, id, a => a.ProviderId == UserId(me), "Rejected", "Pending"))
    .RequireAuthorization(p => p.RequireRole("Provider"));

app.MapPost("/appointments/{id:guid}/cancel", (Guid id, ClaimsPrincipal me, Store db) =>
    ChangeStatus(db, id, a => a.CustomerId == UserId(me), "Cancelled", "Pending", "Confirmed"))
    .RequireAuthorization(p => p.RequireRole("Customer"));

app.Run();

// ---------- Helpers ----------
static Guid UserId(ClaimsPrincipal me) => Guid.Parse(me.FindFirstValue(ClaimTypes.NameIdentifier)!);

static IResult ChangeStatus(Store db, Guid id, Func<Appointment, bool> owns, string next, params string[] from)
{
    lock (db.Gate)
    {
        var a = db.Appointments.FirstOrDefault(x => x.Id == id);
        if (a is null || !owns(a)) return Results.NotFound();
        if (!from.Contains(a.Status)) return Results.Conflict($"A {a.Status} appointment cannot become {next}.");
        a.Status = next;
        return Results.Ok(a);
    }
}

// Call only while holding db.Gate.
List<DateTimeOffset> OpenSlots(Store db, Service service, DateOnly date)
{
    var slots = new List<DateTimeOffset>();
    if (!db.Hours.TryGetValue(service.ProviderId, out var week)) return slots;
    var day = week.FirstOrDefault(h => h.Day == date.DayOfWeek);
    if (day is null) return slots;

    var local = date.ToDateTime(day.Start);
    var close = date.ToDateTime(day.End);
    var length = TimeSpan.FromMinutes(service.DurationMinutes);

    for (; local + length <= close; local += length)
    {
        var start = new DateTimeOffset(local, zone.GetUtcOffset(local));
        var end = start + length;
        var taken = db.Appointments.Any(a => a.ProviderId == service.ProviderId
            && a.Status is "Pending" or "Confirmed"
            && start < a.End && end > a.Start);
        if (!taken && start > DateTimeOffset.UtcNow) slots.Add(start);
    }
    return slots;
}

// ---------- Data (in memory: cleared when the API restarts) ----------
class Store
{
    public object Gate { get; } = new();
    public List<User> Users { get; } = new();
    public List<Service> Services { get; } = new();
    public Dictionary<Guid, List<HoursDto>> Hours { get; } = new();
    public List<Appointment> Appointments { get; } = new();
}

class User
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Role { get; set; } = "";
    public string PasswordHash { get; set; } = "";
}

class Appointment
{
    public Guid Id { get; set; }
    public Guid ServiceId { get; set; }
    public Guid ProviderId { get; set; }
    public Guid CustomerId { get; set; }
    public DateTimeOffset Start { get; set; }
    public DateTimeOffset End { get; set; }
    public string Status { get; set; } = "";
}

record Service(Guid Id, Guid ProviderId, string Name, int DurationMinutes, decimal Price);
record RegisterDto(string Name, string Email, string Password, string Role);
record LoginDto(string Email, string Password);
record ServiceDto(string Name, int DurationMinutes, decimal Price);
record HoursDto(DayOfWeek Day, TimeOnly Start, TimeOnly End);
record BookDto(Guid ServiceId, DateTimeOffset Start);
