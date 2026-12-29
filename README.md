# Booking API (demo, in-memory data)

Run (needs the .NET 10 SDK):

    cd BookingApi
    dotnet run --urls http://localhost:5000

Data is cleared each time the API restarts. No extra NuGet packages are needed.

| Method | Path | Who | Body |
|---|---|---|---|
| POST | /auth/register | anyone | {"name","email","password","role":"Customer" or "Provider"} |
| POST | /auth/login | anyone | {"email","password"} returns accessToken |
| GET | /auth/me | signed in | |
| GET | /services | anyone | |
| POST | /services | provider | {"name","durationMinutes","price"} |
| PUT | /hours | provider | [{"day":"Monday","start":"09:00","end":"17:00"}] |
| GET | /services/{id}/slots?date=2026-12-28 | anyone | |
| POST | /appointments | customer | {"serviceId","start"} (use a value from slots) |
| GET | /appointments | signed in | |
| POST | /appointments/{id}/confirm or /reject | provider | |
| POST | /appointments/{id}/cancel | customer | |

Send the token as: Authorization: Bearer <accessToken>
