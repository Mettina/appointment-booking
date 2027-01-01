using Booking.Domain.Providers;
using Booking.Application.Categories;
using FluentValidation;

namespace Booking.Application.Providers;

/// <summary>Fields used to create or update a provider service.</summary>
public sealed record CreateOrUpdateProviderServiceRequest(
    Guid CategoryId,
    string Name,
    string? Description,
    int DurationMinutes,
    decimal Price);

/// <summary>A service offering shown in provider management and discovery.</summary>
public sealed record ProviderServiceResponse(
    Guid Id,
    Guid ProviderId,
    Guid CategoryId,
    string CategoryName,
    string Name,
    string? Description,
    int DurationMinutes,
    decimal Price);

public interface IProviderServiceCatalog
{
    Task<IReadOnlyList<ProviderServiceResponse>> GetAllServicesAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<ProviderServiceResponse>> GetForProviderAsync(Guid providerId, CancellationToken cancellationToken);
    Task<ProviderServiceResponse?> GetForProviderAsync(Guid providerId, Guid serviceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProviderServiceResponse>> DiscoverAsync(Guid? categoryId, CancellationToken cancellationToken);
    Task<ProviderServiceResponse?> CreateAsync(Guid providerId, CreateOrUpdateProviderServiceRequest request, CancellationToken cancellationToken);
    Task<ProviderServiceResponse?> UpdateAsync(Guid providerId, Guid serviceId, CreateOrUpdateProviderServiceRequest request, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(Guid providerId, Guid serviceId, CancellationToken cancellationToken);
}

public sealed class CreateOrUpdateProviderServiceRequestValidator : AbstractValidator<CreateOrUpdateProviderServiceRequest>
{
    public CreateOrUpdateProviderServiceRequestValidator(ICategoryService categories)
    {
        RuleFor(request => request.CategoryId)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("CategoryId is required.")
            .MustAsync(async (categoryId, cancellationToken) =>
                await categories.GetAsync(categoryId, cancellationToken) is not null)
            .WithMessage("The selected category does not exist.");
        RuleFor(request => request.Name)
            .NotEmpty().WithMessage("Name is required.")
            .MaximumLength(100).WithMessage("Name must be 100 characters or fewer.");
        RuleFor(request => request.Description).MaximumLength(1000)
            .WithMessage("Description must be 1000 characters or fewer.");
        RuleFor(request => request.DurationMinutes).InclusiveBetween(1, 1440)
            .WithMessage("Duration must be between 1 and 1440 minutes.");
        RuleFor(request => request.Price).GreaterThanOrEqualTo(0)
            .WithMessage("Price cannot be negative.");
    }
}

public static class ProviderServiceMappings
{
    public static ProviderServiceResponse ToResponse(this ProviderService service) =>
        new(
            service.Id,
            service.ProviderId,
            service.CategoryId,
            service.Category.Name,
            service.Name,
            service.Description,
            service.DurationMinutes,
            service.Price);
}
