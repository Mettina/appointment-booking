using Booking.Domain.Categories;
using FluentValidation;

namespace Booking.Application.Categories;

/// <summary>Fields used to create a service category.</summary>
public sealed record CreateCategoryRequest(string Name, string? Description);
/// <summary>Fields used to update a service category.</summary>
public sealed record UpdateCategoryRequest(string Name, string? Description);
/// <summary>A service category available for service discovery.</summary>
public sealed record CategoryResponse(Guid Id, string Name, string? Description);

public interface ICategoryService
{
    Task<IReadOnlyList<CategoryResponse>> GetAllAsync(CancellationToken cancellationToken);
    Task<CategoryResponse?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<CategoryWriteResult> CreateAsync(CreateCategoryRequest request, CancellationToken cancellationToken);
    Task<CategoryWriteResult> UpdateAsync(Guid id, UpdateCategoryRequest request, CancellationToken cancellationToken);
    Task<CategoryDeleteResult> DeleteAsync(Guid id, CancellationToken cancellationToken);
}

public enum CategoryDeleteResult { Deleted, NotFound, InUse }

public enum CategoryWriteStatus { Saved, NotFound, NameConflict }

public sealed record CategoryWriteResult(CategoryWriteStatus Status, CategoryResponse? Category);

public sealed class CreateCategoryRequestValidator : AbstractValidator<CreateCategoryRequest>
{
    public CreateCategoryRequestValidator()
    {
        RuleFor(request => request.Name).NotEmpty().MaximumLength(100);
        RuleFor(request => request.Description).MaximumLength(500);
    }
}

public sealed class UpdateCategoryRequestValidator : AbstractValidator<UpdateCategoryRequest>
{
    public UpdateCategoryRequestValidator()
    {
        RuleFor(request => request.Name).NotEmpty().MaximumLength(100);
        RuleFor(request => request.Description).MaximumLength(500);
    }
}

internal static class CategoryMappings
{
    public static CategoryResponse ToResponse(this Category category) =>
        new(category.Id, category.Name, category.Description);
}
