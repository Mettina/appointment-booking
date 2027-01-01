using Booking.Api.Models.Availability;

namespace Booking.Api.Services.Availability;

public sealed class BlockedPeriodStore
{
    private readonly object _lock = new();
    private readonly Dictionary<Guid, BlockedPeriod> _periods = [];

    public BlockedPeriod[] GetAll()
    {
        lock (_lock)
        {
            return _periods.Values
                .OrderBy(period => period.StartsAtUtc)
                .ToArray();
        }
    }

    public BlockedPeriod[] GetForProvider(Guid providerId)
    {
        lock (_lock)
        {
            return _periods.Values
                .Where(period => period.ProviderId == providerId)
                .OrderBy(period => period.StartsAtUtc)
                .ToArray();
        }
    }

    public BlockedPeriod? GetForProvider(Guid providerId, Guid periodId)
    {
        lock (_lock)
        {
            return _periods.TryGetValue(periodId, out var period) && period.ProviderId == providerId
                ? period
                : null;
        }
    }

    public BlockedPeriod? AddIfNotOverlapping(Guid providerId, BlockedPeriodRequest request)
    {
        var startsAtUtc = request.StartsAt.ToUniversalTime();
        var endsAtUtc = request.EndsAt.ToUniversalTime();
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();

        lock (_lock)
        {
            var overlaps = _periods.Values.Any(period =>
                period.ProviderId == providerId &&
                startsAtUtc < period.EndsAtUtc &&
                endsAtUtc > period.StartsAtUtc);

            if (overlaps)
            {
                return null;
            }

            var created = new BlockedPeriod(
                Guid.NewGuid(),
                providerId,
                startsAtUtc,
                endsAtUtc,
                reason);
            _periods.Add(created.Id, created);
            return created;
        }
    }

    public bool Delete(Guid providerId, Guid periodId)
    {
        lock (_lock)
        {
            return _periods.TryGetValue(periodId, out var period)
                && period.ProviderId == providerId
                && _periods.Remove(periodId);
        }
    }
}
