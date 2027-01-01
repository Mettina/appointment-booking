using Booking.Api.Models.Appointments;
using Booking.Api.Models.Reviews;

namespace Booking.Api.Services.Reviews;

public sealed class ReviewStore
{
    private readonly object _lock = new();
    private readonly Dictionary<Guid, Review> _reviewsByAppointment = [];

    public Review[] GetForProvider(Guid providerId)
    {
        lock (_lock)
        {
            return _reviewsByAppointment.Values
                .Where(review => review.ProviderId == providerId)
                .OrderByDescending(review => review.CreatedAtUtc)
                .ToArray();
        }
    }

    public bool TryAddForAppointment(
        Appointment appointment,
        CreateReviewRequest request,
        out Review? review)
    {
        lock (_lock)
        {
            if (_reviewsByAppointment.ContainsKey(appointment.Id))
            {
                review = null;
                return false;
            }

            review = new Review(
                Guid.NewGuid(),
                appointment.Id,
                appointment.ProviderId,
                request.Rating,
                string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim(),
                DateTimeOffset.UtcNow);
            _reviewsByAppointment.Add(appointment.Id, review);
            return true;
        }
    }
}
