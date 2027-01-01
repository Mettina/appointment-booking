using Booking.Application.Categories;
using Booking.Application.Providers;
using Booking.Domain.Categories;
using DomainProviderService = Booking.Domain.Providers.ProviderService;

namespace Booking.Infrastructure.Catalog;

public sealed class InMemoryCatalog : ICategoryService, IProviderServiceCatalog
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, Category> _categories = [];
    private readonly Dictionary<Guid, DomainProviderService> _services = [];

    public Task<IReadOnlyList<CategoryResponse>> GetAllAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            IReadOnlyList<CategoryResponse> result = _categories.Values
                .OrderBy(category => category.Name, StringComparer.OrdinalIgnoreCase)
                .Select(ToResponse)
                .ToArray();
            return Task.FromResult(result);
        }
    }

    public Task<CategoryResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            return Task.FromResult(
                _categories.TryGetValue(id, out var category) ? ToResponse(category) : null);
        }
    }

    public Task<CategoryWriteResult> CreateAsync(
        CreateCategoryRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            var name = request.Name.Trim();
            if (_categories.Values.Any(category =>
                    string.Equals(category.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                return Task.FromResult(new CategoryWriteResult(CategoryWriteStatus.NameConflict, null));
            }

            var category = new Category(Guid.NewGuid(), name, NormalizeDescription(request.Description));
            _categories.Add(category.Id, category);
            return Task.FromResult(new CategoryWriteResult(CategoryWriteStatus.Saved, ToResponse(category)));
        }
    }

    public Task<CategoryWriteResult> UpdateAsync(
        Guid id,
        UpdateCategoryRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            if (!_categories.TryGetValue(id, out var category))
            {
                return Task.FromResult(new CategoryWriteResult(CategoryWriteStatus.NotFound, null));
            }

            var name = request.Name.Trim();
            if (_categories.Values.Any(other =>
                    other.Id != id &&
                    string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                return Task.FromResult(new CategoryWriteResult(CategoryWriteStatus.NameConflict, null));
            }

            category.Update(name, NormalizeDescription(request.Description));
            return Task.FromResult(new CategoryWriteResult(CategoryWriteStatus.Saved, ToResponse(category)));
        }
    }

    public Task<CategoryDeleteResult> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            if (!_categories.ContainsKey(id))
            {
                return Task.FromResult(CategoryDeleteResult.NotFound);
            }

            if (_services.Values.Any(service => service.CategoryId == id))
            {
                return Task.FromResult(CategoryDeleteResult.InUse);
            }

            _categories.Remove(id);
            return Task.FromResult(CategoryDeleteResult.Deleted);
        }
    }

    public Task<IReadOnlyList<ProviderServiceResponse>> GetAllServicesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            IReadOnlyList<ProviderServiceResponse> result = _services.Values
                .OrderBy(service => service.Name, StringComparer.OrdinalIgnoreCase)
                .Select(ProviderServiceMappings.ToResponse)
                .ToArray();
            return Task.FromResult(result);
        }
    }

    public Task<IReadOnlyList<ProviderServiceResponse>> GetForProviderAsync(
        Guid providerId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            IReadOnlyList<ProviderServiceResponse> result = _services.Values
                .Where(service => service.ProviderId == providerId)
                .OrderBy(service => service.Name, StringComparer.OrdinalIgnoreCase)
                .Select(ProviderServiceMappings.ToResponse)
                .ToArray();
            return Task.FromResult(result);
        }
    }

    public Task<ProviderServiceResponse?> GetForProviderAsync(
        Guid providerId,
        Guid serviceId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            var result = _services.TryGetValue(serviceId, out var service) && service.ProviderId == providerId
                ? ProviderServiceMappings.ToResponse(service)
                : null;
            return Task.FromResult(result);
        }
    }

    public Task<IReadOnlyList<ProviderServiceResponse>> DiscoverAsync(
        Guid? categoryId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            IReadOnlyList<ProviderServiceResponse> result = _services.Values
                .Where(service => categoryId is null || service.CategoryId == categoryId)
                .OrderBy(service => service.Name, StringComparer.OrdinalIgnoreCase)
                .Select(ProviderServiceMappings.ToResponse)
                .ToArray();
            return Task.FromResult(result);
        }
    }

    public Task<ProviderServiceResponse?> CreateAsync(
        Guid providerId,
        CreateOrUpdateProviderServiceRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            if (!_categories.TryGetValue(request.CategoryId, out var category))
            {
                return Task.FromResult<ProviderServiceResponse?>(null);
            }

            var service = new DomainProviderService(
                Guid.NewGuid(),
                providerId,
                category,
                request.Name.Trim(),
                NormalizeDescription(request.Description),
                request.DurationMinutes,
                request.Price);
            _services.Add(service.Id, service);
            return Task.FromResult<ProviderServiceResponse?>(ProviderServiceMappings.ToResponse(service));
        }
    }

    public Task<ProviderServiceResponse?> UpdateAsync(
        Guid providerId,
        Guid serviceId,
        CreateOrUpdateProviderServiceRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            if (!_services.TryGetValue(serviceId, out var service) ||
                service.ProviderId != providerId ||
                !_categories.TryGetValue(request.CategoryId, out var category))
            {
                return Task.FromResult<ProviderServiceResponse?>(null);
            }

            service.Update(
                category,
                request.Name.Trim(),
                NormalizeDescription(request.Description),
                request.DurationMinutes,
                request.Price);
            return Task.FromResult<ProviderServiceResponse?>(ProviderServiceMappings.ToResponse(service));
        }
    }

    public Task<bool> DeleteAsync(
        Guid providerId,
        Guid serviceId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            var deleted = _services.TryGetValue(serviceId, out var service) &&
                service.ProviderId == providerId &&
                _services.Remove(serviceId);
            return Task.FromResult(deleted);
        }
    }

    private static CategoryResponse ToResponse(Category category) =>
        new(category.Id, category.Name, category.Description);

    private static string? NormalizeDescription(string? description) =>
        string.IsNullOrWhiteSpace(description) ? null : description.Trim();
}
