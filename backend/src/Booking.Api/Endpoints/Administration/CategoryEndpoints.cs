using Booking.Application.Categories;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Booking.Api.Endpoints.Administration;

public static class CategoryEndpoints
{
    public static IEndpointRouteBuilder MapCategoryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/api/admin/categories")
            .WithTags("Categories")
            .RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" });

        admin.MapGet("", async Task<Ok<IReadOnlyList<CategoryResponse>>> (
            ICategoryService categories, CancellationToken cancellationToken) =>
            TypedResults.Ok(await categories.GetAllAsync(cancellationToken)))
            .WithName("GetCategories")
            .WithSummary("List the category catalog")
            .WithDescription("Returns all categories alphabetically for administrator management.")
            .Produces<IReadOnlyList<CategoryResponse>>();

        admin.MapPost("", async Task<Results<Created<CategoryResponse>, Conflict<string>, ValidationProblem>> (
            CreateCategoryRequest request,
            IValidator<CreateCategoryRequest> validator,
            ICategoryService categories,
            CancellationToken cancellationToken) =>
        {
            var validation = await validator.ValidateAsync(request, cancellationToken);
            if (!validation.IsValid)
                return TypedResults.ValidationProblem(validation.ToDictionary());

            var result = await categories.CreateAsync(request, cancellationToken);
            return result.Status == CategoryWriteStatus.NameConflict
                ? TypedResults.Conflict("A category with this name already exists.")
                : TypedResults.Created(
                    $"/api/admin/categories/{result.Category!.Id}",
                    result.Category);
        })
            .WithName("CreateCategory")
            .WithSummary("Add a category to the catalog")
            .WithDescription("Creates a category that providers can assign to their services.")
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status409Conflict);

        admin.MapPut("/{categoryId:guid}", async Task<Results<Ok<CategoryResponse>, Conflict<string>, NotFound, ValidationProblem>> (
            Guid categoryId,
            UpdateCategoryRequest request,
            IValidator<UpdateCategoryRequest> validator,
            ICategoryService categories,
            CancellationToken cancellationToken) =>
        {
            var validation = await validator.ValidateAsync(request, cancellationToken);
            if (!validation.IsValid)
                return TypedResults.ValidationProblem(validation.ToDictionary());

            var updated = await categories.UpdateAsync(categoryId, request, cancellationToken);
            return updated.Status switch
            {
                CategoryWriteStatus.NotFound => TypedResults.NotFound(),
                CategoryWriteStatus.NameConflict => TypedResults.Conflict("A category with this name already exists."),
                _ => TypedResults.Ok(updated.Category!)
            };
        })
            .WithName("UpdateCategory")
            .WithSummary("Update a category")
            .WithDescription("Replaces the name and description of an existing category.")
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        admin.MapDelete("/{categoryId:guid}", async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
            Guid categoryId,
            ICategoryService categories,
            CancellationToken cancellationToken) =>
        {
            var result = await categories.DeleteAsync(categoryId, cancellationToken);
            return result switch
            {
                CategoryDeleteResult.Deleted => TypedResults.NoContent(),
                CategoryDeleteResult.NotFound => TypedResults.NotFound(),
                _ => TypedResults.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Category is in use",
                    detail: "A category assigned to one or more services cannot be deleted.")
            };
        })
            .WithName("DeleteCategory")
            .WithSummary("Delete an unused category")
            .WithDescription("Returns 409 Conflict if one or more provider services use this category.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        endpoints.MapGet("/api/categories", async Task<Ok<IReadOnlyList<CategoryResponse>>> (
            ICategoryService categories, CancellationToken cancellationToken) =>
            TypedResults.Ok(await categories.GetAllAsync(cancellationToken)))
            .AllowAnonymous()
            .WithTags("Categories")
            .WithName("BrowseCategories")
            .WithSummary("Browse categories for service discovery")
            .WithDescription("Lists the category catalog without requiring authentication.")
            .Produces<IReadOnlyList<CategoryResponse>>();

        return endpoints;
    }
}
