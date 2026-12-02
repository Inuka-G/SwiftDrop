using SwiftDrop.Parcels.Contracts.Events;
using SwiftDrop.Webhooks.Contracts;

namespace SwiftDrop.Webhooks.Business.Services;

public interface IWebhookService
{
    Task<WebhookEndpointDto> GetEndpointAsync(Guid merchantId, CancellationToken ct = default);
    Task<WebhookEndpointDto> UpsertEndpointAsync(Guid merchantId, UpsertWebhookEndpointRequest request, CancellationToken ct = default);
    Task<WebhookEndpointDto> RotateSecretAsync(Guid merchantId, CancellationToken ct = default);
    Task<WebhookDeliveriesPage> ListDeliveriesAsync(
        Guid merchantId,
        Guid? parcelId,
        string? status,
        int page,
        int pageSize,
        CancellationToken ct = default);
    Task<WebhookDeliveryDto> SendTestWebhookAsync(Guid merchantId, Guid? parcelId, CancellationToken ct = default);
    Task<WebhookDeliveryDto> RetryDeliveryAsync(Guid merchantId, Guid deliveryId, CancellationToken ct = default);
    Task DispatchStatusChangedAsync(ParcelStatusChangedIntegrationEvent evt, CancellationToken ct = default);
    Task<int> ProcessDueRetriesAsync(CancellationToken ct = default);
}
