namespace Booking.Api.Services.AI;

public sealed class OpenAiOptions
{
    public string? ApiKey { get; set; }

    public string Model { get; set; } = "gpt-4.1-mini";

    public string Endpoint { get; set; } = "https://api.openai.com/v1/responses";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}
