using SwiftDrop.SharedKernel.Abstractions;
using SwiftDrop.Webhooks.Contracts;

namespace SwiftDrop.Webhooks.Data.Entities;

public sealed class WebhookDelivery : BaseEntity
{
    private WebhookDelivery() { }

    public WebhookDelivery(
        Guid merchantId,
        Guid? webhookEndpointId,
        Guid eventId,
        Guid? parcelId,
        string? trackingNumber,
        string eventType,
        string? previousStatus,
        string? newStatus,
        string targetUrl,
        string payloadJson,
        string signatureHeader,
        int maxAttempts,
        DateTime nowUtc)
    {
        MerchantId = merchantId;
        WebhookEndpointId = webhookEndpointId;
        EventId = eventId;
        ParcelId = parcelId;
        TrackingNumber = trackingNumber;
        EventType = eventType;
        PreviousStatus = previousStatus;
        NewStatus = newStatus;
        TargetUrl = targetUrl;
        PayloadJson = payloadJson;
        SignatureHeader = signatureHeader;
        Status = WebhookDeliveryStatuses.Pending;
        AttemptCount = 0;
        MaxAttempts = maxAttempts;
        CreatedAtUtc = nowUtc;
    }

    public Guid MerchantId { get; private set; }
    public Guid? WebhookEndpointId { get; private set; }
    public Guid EventId { get; private set; }
    public Guid? ParcelId { get; private set; }
    public string? TrackingNumber { get; private set; }
    public string EventType { get; private set; } = default!;
    public string? PreviousStatus { get; private set; }
    public string? NewStatus { get; private set; }
    public string TargetUrl { get; private set; } = default!;
    public string PayloadJson { get; private set; } = default!;
    public string SignatureHeader { get; private set; } = default!;
    public string Status { get; private set; } = WebhookDeliveryStatuses.Pending;
    public int AttemptCount { get; private set; }
    public int MaxAttempts { get; private set; }
    public int? HttpStatusCode { get; private set; }
    public string? ResponseBody { get; private set; }
    public string? ErrorMessage { get; private set; }
    public DateTime? LastAttemptAtUtc { get; private set; }
    public DateTime? NextRetryAtUtc { get; private set; }
    public DateTime? DeliveredAtUtc { get; private set; }

    public void MarkDelivered(int httpStatusCode, string? responseBody, DateTime nowUtc)
    {
        AttemptCount++;
        HttpStatusCode = httpStatusCode;
        ResponseBody = Truncate(responseBody, 1000);
        ErrorMessage = null;
        Status = WebhookDeliveryStatuses.Delivered;
        LastAttemptAtUtc = nowUtc;
        NextRetryAtUtc = null;
        DeliveredAtUtc = nowUtc;
    }

    public void MarkAttemptFailed(
        int? httpStatusCode,
        string? responseBody,
        string errorMessage,
        DateTime nowUtc,
        TimeSpan? retryDelay)
    {
        AttemptCount++;
        HttpStatusCode = httpStatusCode;
        ResponseBody = Truncate(responseBody, 1000);
        ErrorMessage = Truncate(errorMessage, 500);
        LastAttemptAtUtc = nowUtc;

        if (AttemptCount < MaxAttempts && retryDelay.HasValue)
        {
            Status = WebhookDeliveryStatuses.Retrying;
            NextRetryAtUtc = nowUtc.Add(retryDelay.Value);
        }
        else
        {
            Status = WebhookDeliveryStatuses.Failed;
            NextRetryAtUtc = null;
        }
    }

    public void PrepareManualRetry(string targetUrl, string signatureHeader)
    {
        TargetUrl = targetUrl;
        SignatureHeader = signatureHeader;
        Status = WebhookDeliveryStatuses.Pending;
        NextRetryAtUtc = null;
        if (AttemptCount >= MaxAttempts)
            MaxAttempts = AttemptCount + 1;
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value)) return value;
        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
