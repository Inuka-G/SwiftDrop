using SwiftDrop.Webhooks.Contracts;
using SwiftDrop.Webhooks.Data.Entities;

namespace SwiftDrop.Webhooks.Data.Repositories;

public interface IWebhookRepository
{
    Task<WebhookEndpoint?> GetEndpointByMerchantIdAsync(Guid merchantId, CancellationToken ct = default);
    Task AddEndpointAsync(WebhookEndpoint endpoint, CancellationToken ct = default);

    Task<bool> ExistsDeliveryForEventAsync(Guid eventId, Guid merchantId, CancellationToken ct = default);
    Task AddDeliveryAsync(WebhookDelivery delivery, CancellationToken ct = default);
    Task<WebhookDelivery?> GetDeliveryByIdAsync(Guid deliveryId, CancellationToken ct = default);
    Task<(IReadOnlyList<WebhookDelivery> Items, int TotalCount, WebhookDeliverySummaryDto Summary)> ListDeliveriesAsync(
        Guid merchantId,
        Guid? parcelId,
        string? status,
        int offset,
        int limit,
        CancellationToken ct = default);
    Task<IReadOnlyList<WebhookDelivery>> GetDueRetriesAsync(DateTime utcNow, int batchSize, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
