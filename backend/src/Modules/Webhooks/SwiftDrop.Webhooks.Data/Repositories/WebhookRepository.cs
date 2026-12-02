using Microsoft.EntityFrameworkCore;
using SwiftDrop.Webhooks.Contracts;
using SwiftDrop.Webhooks.Data.Entities;
using SwiftDrop.Webhooks.Data.Persistence;

namespace SwiftDrop.Webhooks.Data.Repositories;

internal sealed class WebhookRepository(WebhooksDbContext db) : IWebhookRepository
{
    public Task<WebhookEndpoint?> GetEndpointByMerchantIdAsync(Guid merchantId, CancellationToken ct = default) =>
        db.WebhookEndpoints.FirstOrDefaultAsync(e => e.MerchantId == merchantId, ct);

    public async Task AddEndpointAsync(WebhookEndpoint endpoint, CancellationToken ct = default) =>
        await db.WebhookEndpoints.AddAsync(endpoint, ct);

    public Task<bool> ExistsDeliveryForEventAsync(Guid eventId, Guid merchantId, CancellationToken ct = default) =>
        db.WebhookDeliveries.AsNoTracking().AnyAsync(d => d.EventId == eventId && d.MerchantId == merchantId, ct);

    public async Task AddDeliveryAsync(WebhookDelivery delivery, CancellationToken ct = default) =>
        await db.WebhookDeliveries.AddAsync(delivery, ct);

    public Task<WebhookDelivery?> GetDeliveryByIdAsync(Guid deliveryId, CancellationToken ct = default) =>
        db.WebhookDeliveries.FirstOrDefaultAsync(d => d.Id == deliveryId, ct);

    public async Task<(IReadOnlyList<WebhookDelivery> Items, int TotalCount, WebhookDeliverySummaryDto Summary)> ListDeliveriesAsync(
        Guid merchantId,
        Guid? parcelId,
        string? status,
        int offset,
        int limit,
        CancellationToken ct = default)
    {
        var baseQuery = db.WebhookDeliveries.AsNoTracking()
            .Where(d => d.MerchantId == merchantId);

        if (parcelId.HasValue)
            baseQuery = baseQuery.Where(d => d.ParcelId == parcelId.Value);

        var statusCounts = await baseQuery
            .GroupBy(d => d.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var deliveredCount = statusCounts.FirstOrDefault(x => x.Status == WebhookDeliveryStatuses.Delivered)?.Count ?? 0;
        var retryingCount = statusCounts.FirstOrDefault(x => x.Status == WebhookDeliveryStatuses.Retrying)?.Count ?? 0;
        var failedCount = statusCounts.FirstOrDefault(x => x.Status == WebhookDeliveryStatuses.Failed)?.Count ?? 0;
        var pendingCount = statusCounts.FirstOrDefault(x => x.Status == WebhookDeliveryStatuses.Pending)?.Count ?? 0;
        var summary = new WebhookDeliverySummaryDto(
            deliveredCount + retryingCount + failedCount + pendingCount,
            deliveredCount,
            retryingCount,
            failedCount,
            pendingCount);

        var filteredQuery = status is not null
            ? baseQuery.Where(d => d.Status == status)
            : baseQuery;

        var totalCount = await filteredQuery.CountAsync(ct);
        var items = await filteredQuery
            .OrderByDescending(d => d.CreatedAtUtc)
            .ThenByDescending(d => d.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(ct);

        return (items, totalCount, summary);
    }

    public async Task<IReadOnlyList<WebhookDelivery>> GetDueRetriesAsync(DateTime utcNow, int batchSize, CancellationToken ct = default) =>
        await db.WebhookDeliveries
            .Where(d => d.Status == WebhookDeliveryStatuses.Retrying && d.NextRetryAtUtc != null && d.NextRetryAtUtc <= utcNow)
            .OrderBy(d => d.NextRetryAtUtc)
            .Take(batchSize)
            .ToListAsync(ct);

    public Task SaveChangesAsync(CancellationToken ct = default) =>
        db.SaveChangesAsync(ct);
}
