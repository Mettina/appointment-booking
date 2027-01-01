using Booking.Domain.Categories;

namespace Booking.Domain.Providers;

public sealed class ProviderService
{
    private ProviderService() { }

    public ProviderService(
        Guid id,
        Guid providerId,
        Category category,
        string name,
        string? description,
        int durationMinutes,
        decimal price)
    {
        Id = id;
        ProviderId = providerId;
        CategoryId = category.Id;
        Category = category;
        Name = name;
        Description = description;
        DurationMinutes = durationMinutes;
        Price = price;
    }

    public Guid Id { get; private set; }
    public Guid ProviderId { get; private set; }
    public Guid CategoryId { get; private set; }
    public Category Category { get; private set; } = null!;
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public int DurationMinutes { get; private set; }
    public decimal Price { get; private set; }

    public void Update(Category category, string name, string? description, int durationMinutes, decimal price)
    {
        CategoryId = category.Id;
        Category = category;
        Name = name;
        Description = description;
        DurationMinutes = durationMinutes;
        Price = price;
    }
}
