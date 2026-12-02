using SwiftDrop.Reporting.Contracts;
using SwiftDrop.Parcels.Contracts;

namespace SwiftDrop.Reporting.Business.Services;

internal sealed class ReportService(IParcelReportingDirectory parcels, IReportDateResolver dateResolver, TimeProvider timeProvider) : IReportService
{
    public async Task<ReportResult<DeliveriesPerDayResponse>> GetDeliveriesPerDayAsync(DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (!TryRange(from, to, out var start, out var end)) return ReportResult<DeliveriesPerDayResponse>.Fail(ReportFailure.InvalidDateRange);
        var byDate = await GetRangeAsync(start, end, ct);
        var days = Enumerable.Range(0, end.DayNumber - start.DayNumber + 1).Select(offset =>
        {
            var date = start.AddDays(offset);
            byDate.TryGetValue(date, out var item);
            return new DailyDeliveryCountDto(date, item?.Created ?? 0, item?.Delivered ?? 0, item?.Failed ?? 0);
        }).ToArray();
        return ReportResult<DeliveriesPerDayResponse>.Success(new(days));
    }

    public async Task<ReportResult<SuccessFailureRateResponse>> GetSuccessFailureRateAsync(DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (!TryRange(from, to, out var start, out var end)) return ReportResult<SuccessFailureRateResponse>.Fail(ReportFailure.InvalidDateRange);
        var stats = await GetRangeAsync(start, end, ct);
        var delivered = stats.Values.Sum(x => x.Delivered);
        var failed = stats.Values.Sum(x => x.Failed);
        var total = delivered + failed;
        return ReportResult<SuccessFailureRateResponse>.Success(new(start, end, delivered, failed, total,
            total == 0 ? null : (decimal)delivered / total));
    }

    public async Task<ReportingSummaryResponse> GetSummaryAsync(CancellationToken ct)
    {
        var date = dateResolver.FromUtc(timeProvider.GetUtcNow());
        var stats = await GetRangeAsync(date, date, ct);
        stats.TryGetValue(date, out var item);
        var delivered = item?.Delivered ?? 0;
        var failed = item?.Failed ?? 0;
        var total = delivered + failed;
        return new(date, item?.Created ?? 0, delivered, failed, total == 0 ? null : (decimal)delivered / total);
    }

    private async Task<Dictionary<DateOnly, DailyCounts>> GetRangeAsync(DateOnly start, DateOnly end, CancellationToken ct)
    {
        var counts = new Dictionary<DateOnly, DailyCounts>();
        DailyCounts ForDate(DateOnly date)
        {
            if (!counts.TryGetValue(date, out var item)) counts[date] = item = new DailyCounts();
            return item;
        }

        // Parcels is authoritative. Calculate reports from its PII-free contract view
        // so an unavailable broker or a failed consumer cannot leave admin at zero.
        foreach (var parcel in await parcels.GetReportingSnapshotAsync(ct))
        {
            var createdDate = dateResolver.FromUtc(parcel.CreatedAtUtc);
            if (createdDate >= start && createdDate <= end) ForDate(createdDate).Created++;

            var statusDate = dateResolver.FromUtc(parcel.UpdatedAtUtc);
            if (statusDate < start || statusDate > end) continue;
            if (string.Equals(parcel.CurrentStatus, "Delivered", StringComparison.OrdinalIgnoreCase))
                ForDate(statusDate).Delivered++;
            else if (string.Equals(parcel.CurrentStatus, "Failed", StringComparison.OrdinalIgnoreCase))
                ForDate(statusDate).Failed++;
        }

        return counts;
    }

    private sealed class DailyCounts
    {
        public int Created { get; set; }
        public int Delivered { get; set; }
        public int Failed { get; set; }
    }

    private static bool TryRange(DateOnly? from, DateOnly? to, out DateOnly start, out DateOnly end)
    {
        start = from.GetValueOrDefault();
        end = to.GetValueOrDefault();
        return from.HasValue && to.HasValue && start <= end && end.DayNumber - start.DayNumber + 1 <= ReportQueryLimits.MaximumRangeDays;
    }
}
