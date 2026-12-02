namespace SwiftDrop.Webhooks.Contracts;

public static class WebhookDeliveryStatuses
{
    public const string Pending = "Pending";
    public const string Delivered = "Delivered";
    public const string Retrying = "Retrying";
    public const string Failed = "Failed";

    public static readonly IReadOnlyList<string> All =
        [Pending, Delivered, Retrying, Failed];
}

public sealed record WebhookEndpointDto(
    Guid Id,
    Guid MerchantId,
    string? Url,
    bool IsActive,
    bool HasSecret,
    string? SecretPreview,
    string? SigningSecret,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record UpsertWebhookEndpointRequest(
    string? Url,
    bool IsActive = true);

public sealed record SendTestWebhookRequest(
    Guid? ParcelId = null);

public sealed record WebhookDeliveryDto(
    Guid Id,
    Guid MerchantId,
    Guid EventId,
    Guid? ParcelId,
    string? TrackingNumber,
    string EventType,
    string? PreviousStatus,
    string? NewStatus,
    string TargetUrl,
    string Status,
    int AttemptCount,
    int MaxAttempts,
    int? HttpStatusCode,
    string? ResponseBody,
    string? ErrorMessage,
    string PayloadJson,
    string SignatureHeader,
    DateTime CreatedAtUtc,
    DateTime? LastAttemptAtUtc,
    DateTime? NextRetryAtUtc,
    DateTime? DeliveredAtUtc);

public sealed record WebhookDeliverySummaryDto(
    int TotalCount,
    int DeliveredCount,
    int RetryingCount,
    int FailedCount,
    int PendingCount);

public sealed record WebhookDeliveriesPage(
    IReadOnlyList<WebhookDeliveryDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    WebhookDeliverySummaryDto Summary);
