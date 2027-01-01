using FluentValidation;

namespace Booking.Api.Models.Reviews;

public static class CreateReviewRequestValidator
{
    public static IDictionary<string, string[]> Validate(CreateReviewRequest request) =>
        new CreateReviewFluentValidator().Validate(request).ToDictionary();
}

public sealed class CreateReviewFluentValidator : AbstractValidator<CreateReviewRequest>
{
    public CreateReviewFluentValidator()
    {
        RuleFor(request => request.Rating).InclusiveBetween(1, 5)
            .WithMessage("Rating must be between 1 and 5.");
        RuleFor(request => request.Comment).MaximumLength(1000)
            .WithMessage("Comment cannot exceed 1000 characters.");
    }
}
