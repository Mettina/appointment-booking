using Booking.Api.Models.Providers;

namespace Booking.Api.Services.Providers;

public sealed class ProviderServiceStore
{
    private readonly object _lock = new();
    private readonly Dictionary<Guid, ProviderService> _services = [];

    public ProviderService[] GetAll()
    {
        lock (_lock)
        {
            return _services.Values
                .OrderBy(service => service.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
    }

    public ProviderService[] GetForProvider(Guid providerId)
    {
        lock (_lock)
        {
            return _services.Values
                .Where(service => service.ProviderId == providerId)
                .OrderBy(service => service.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
    }

    public ProviderService? GetForProvider(Guid providerId, Guid serviceId)
    {
        lock (_lock)
        {
            return _services.TryGetValue(serviceId, out var service) && service.ProviderId == providerId
                ? service
                : null;
        }
    }

    public ProviderService Add(Guid providerId, ServiceRequest request)
    {
        var service = new ProviderService(
            Guid.NewGuid(),
            providerId,
            request.Name.Trim(),
            NormalizeDescription(request.Description),
            request.DurationMinutes,
            request.Price);

        lock (_lock)
        {
            _services.Add(service.Id, service);
        }

        return service;
    }

    public bool Update(Guid providerId, Guid serviceId, ServiceRequest request)
    {
        lock (_lock)
        {
            if (!_services.TryGetValue(serviceId, out var existing) || existing.ProviderId != providerId)
            {
                return false;
            }

            _services[serviceId] = existing with
            {
                Name = request.Name.Trim(),
                Description = NormalizeDescription(request.Description),
                DurationMinutes = request.DurationMinutes,
                Price = request.Price
            };
            return true;
        }
    }

    public bool Delete(Guid providerId, Guid serviceId)
    {
        lock (_lock)
        {
            return _services.TryGetValue(serviceId, out var service)
                && service.ProviderId == providerId
                && _services.Remove(serviceId);
        }
    }

    private static string? NormalizeDescription(string? description) =>
        string.IsNullOrWhiteSpace(description) ? null : description.Trim();
}
