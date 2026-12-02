using Microsoft.Extensions.Logging;
using SwiftDrop.Parcels.Contracts.Events;
using SwiftDrop.SharedKernel.Messaging;
using SwiftDrop.Webhooks.Business.Services;

namespace SwiftDrop.Webhooks.Business.Handlers;

internal sealed class ParcelStatusWebhookHandler(
    ILogger<ParcelStatusWebhookHandler> log,
    IWebhookService? webhookService = null)
    : IIntegrationEventHandler<ParcelStatusChanged>
{
    public async Task HandleAsync(ParcelStatusChanged e, CancellationToken ct)
    {
        log.LogInformation(
            "Webhook: parcel {Tracking} moved {Old} -> {New} (MerchantId: {MerchantId})",
            e.TrackingNumber, e.OldStatus, e.NewStatus, e.MerchantId);

        if (webhookService is null)
            return;

        var integrationEvent = new ParcelStatusChangedIntegrationEvent(
            e.EventId,
            e.ParcelId,
            e.TrackingNumber,
            e.CustomerId,
            e.CourierId,
            e.OldStatus,
            e.NewStatus,
            e.Note,
            e.OccurredOnUtc,
            e.MerchantId);

        await webhookService.DispatchStatusChangedAsync(integrationEvent, ct);
    }
}
