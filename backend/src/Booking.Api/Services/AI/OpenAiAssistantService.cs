using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Booking.Api.Models.AI;

namespace Booking.Api.Services.AI;

public sealed class OpenAiAssistantService(HttpClient httpClient, OpenAiOptions options)
{
    public bool IsConfigured => options.IsConfigured;

    public async Task<string> GenerateMessageAsync(
        string customerMessage,
        AssistantResponse verifiedResults,
        CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("OpenAI:ApiKey is not configured.");
        }

        var resultContext = JsonSerializer.Serialize(new
        {
            services = verifiedResults.MatchingServices.Select(service => new
            {
                service.Id,
                service.ProviderId,
                service.Name,
                service.Description,
                service.DurationMinutes,
                service.Price
            }),
            availableSlots = verifiedResults.AvailableSlots
        });
        var requestBody = JsonSerializer.Serialize(new
        {
            model = options.Model,
            store = false,
            max_output_tokens = 220,
            input = new object[]
            {
                new
                {
                    role = "system",
                    content = "You are an appointment search assistant. Explain only the service and slot data provided by the application. Do not invent availability, change IDs or times, ask for private data, or book, cancel, or modify appointments. Booking must be done through the authenticated API after customer confirmation."
                },
                new
                {
                    role = "user",
                    content = $"Customer request: {customerMessage}{Environment.NewLine}Application-verified results (UTC slots): {resultContext}"
                }
            }
        });

        using var request = new HttpRequestMessage(HttpMethod.Post, options.Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
        request.Content = new StringContent(requestBody, Encoding.UTF8, "application/json");

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"OpenAI request failed with HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(responseBody);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("output", out var output) ||
            output.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("OpenAI response did not contain a valid output array.");
        }

        foreach (var item in output.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !item.TryGetProperty("type", out var itemType) ||
                itemType.ValueKind != JsonValueKind.String ||
                itemType.GetString() != "message")
            {
                continue;
            }

            if (!item.TryGetProperty("content", out var content) ||
                content.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("OpenAI message did not contain a valid content array.");
            }

            foreach (var contentItem in content.EnumerateArray())
            {
                if (contentItem.ValueKind != JsonValueKind.Object ||
                    !contentItem.TryGetProperty("type", out var contentType) ||
                    contentType.ValueKind != JsonValueKind.String ||
                    contentType.GetString() != "output_text")
                {
                    continue;
                }

                if (!contentItem.TryGetProperty("text", out var text) ||
                    text.ValueKind != JsonValueKind.String)
                {
                    throw new InvalidDataException("OpenAI assistant message did not contain valid text.");
                }

                var message = text.GetString();
                if (!string.IsNullOrWhiteSpace(message) && message.Length <= 4000)
                {
                    return message;
                }
            }
        }

        throw new InvalidDataException("OpenAI response did not contain a valid assistant message.");
    }
}
