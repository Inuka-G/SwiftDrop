using Microsoft.Extensions.Logging;
using SwiftDrop.Parcels.Contracts.Events;
using SwiftDrop.SharedKernel.Messaging;
using SwiftDrop.Webhooks.Business.Services;

namespace SwiftDrop.Webhooks.Business.Handlers;

internal sealed class ParcelStatusChangedWebhookHandler(
    IWebhookService webhookService,
    ILogger<ParcelStatusChangedWebhookHandler> log)
    : IIntegrationEventHandler<ParcelStatusChangedIntegrationEvent>
{
    public async Task HandleAsync(ParcelStatusChangedIntegrationEvent e, CancellationToken ct)
    {
        log.LogInformation(
            "Webhook event received: parcel {Tracking} moved {Old} -> {New} (MerchantId: {MerchantId})",
            e.TrackingNumber, e.PreviousStatus, e.NewStatus, e.MerchantId);

        await webhookService.DispatchStatusChangedAsync(e, ct);
    }
}
