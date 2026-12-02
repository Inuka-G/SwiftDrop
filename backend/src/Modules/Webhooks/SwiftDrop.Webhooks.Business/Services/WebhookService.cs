using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SwiftDrop.Merchants.Contracts;
using SwiftDrop.Parcels.Contracts;
using SwiftDrop.Parcels.Contracts.Events;
using SwiftDrop.SharedKernel.Exceptions;
using SwiftDrop.Webhooks.Contracts;
using SwiftDrop.Webhooks.Data.Entities;
using SwiftDrop.Webhooks.Data.Repositories;

namespace SwiftDrop.Webhooks.Business.Services;

internal sealed class WebhookService(
    IWebhookRepository repository,
    IMerchantAccess merchantAccess,
    IMerchantOrderQueries merchantOrders,
    IHttpClientFactory httpClientFactory,
    TimeProvider clock,
    ILogger<WebhookService> logger) : IWebhookService
{
    internal const int DefaultMaxAttempts = 4;
    private static readonly TimeSpan[] RetryBackoffs =
    [
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(20),
        TimeSpan.FromSeconds(60),
    ];

    public async Task<WebhookEndpointDto> GetEndpointAsync(Guid merchantId, CancellationToken ct = default)
    {
        var endpoint = await EnsureSyncedEndpointAsync(merchantId, ct);
        if (endpoint is null)
        {
            var now = clock.GetUtcNow().UtcDateTime;
            return new WebhookEndpointDto(
                Guid.Empty,
                merchantId,
                Url: null,
                IsActive: false,
                HasSecret: false,
                SecretPreview: null,
                SigningSecret: null,
                CreatedAtUtc: now,
                UpdatedAtUtc: now);
        }

        return ToEndpointDto(endpoint);
    }

    public async Task<WebhookEndpointDto> UpsertEndpointAsync(
        Guid merchantId,
        UpsertWebhookEndpointRequest request,
        CancellationToken ct = default)
    {
        var normalizedUrl = NormalizeAndValidateUrl(request.Url);
        var now = clock.GetUtcNow().UtcDateTime;

        var endpoint = await repository.GetEndpointByMerchantIdAsync(merchantId, ct);
        if (endpoint is null)
        {
            var secret = WebhookSignature.GenerateSecret();
            endpoint = new WebhookEndpoint(merchantId, normalizedUrl, secret, request.IsActive, now);
            await repository.AddEndpointAsync(endpoint, ct);
        }
        else
        {
            endpoint.Update(normalizedUrl, request.IsActive, now);
        }

        await repository.SaveChangesAsync(ct);
        await merchantAccess.UpdateWebhookAsync(merchantId, endpoint.Url, endpoint.SigningSecret, ct);
        return ToEndpointDto(endpoint);
    }

    public async Task<WebhookEndpointDto> RotateSecretAsync(Guid merchantId, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var newSecret = WebhookSignature.GenerateSecret();
        var endpoint = await EnsureSyncedEndpointAsync(merchantId, ct);

        if (endpoint is null)
        {
            endpoint = new WebhookEndpoint(merchantId, url: null, newSecret, isActive: false, now);
            await repository.AddEndpointAsync(endpoint, ct);
        }
        else
        {
            endpoint.RotateSecret(newSecret, now);
        }

        await repository.SaveChangesAsync(ct);
        await merchantAccess.UpdateWebhookAsync(merchantId, endpoint.Url, endpoint.SigningSecret, ct);
        return ToEndpointDto(endpoint);
    }

    public async Task<WebhookDeliveriesPage> ListDeliveriesAsync(
        Guid merchantId,
        Guid? parcelId,
        string? status,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
            throw new BadRequestException("Use a positive page and a pageSize between 1 and 100.");

        string? canonicalStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            canonicalStatus = WebhookDeliveryStatuses.All.FirstOrDefault(s =>
                string.Equals(s, status.Trim(), StringComparison.OrdinalIgnoreCase));
            if (canonicalStatus is null)
                throw new BadRequestException("Unknown webhook delivery status.");
        }

        var (items, totalCount, summary) = await repository.ListDeliveriesAsync(
            merchantId, parcelId, canonicalStatus, (page - 1) * pageSize, pageSize, ct);

        return new WebhookDeliveriesPage(
            items.Select(ToDeliveryDto).ToArray(),
            page,
            pageSize,
            totalCount,
            summary);
    }

    public async Task<WebhookDeliveryDto> SendTestWebhookAsync(Guid merchantId, Guid? parcelId, CancellationToken ct = default)
    {
        var endpoint = await EnsureSyncedEndpointAsync(merchantId, ct);
        if (endpoint is null || string.IsNullOrWhiteSpace(endpoint.Url) || !endpoint.IsActive)
            throw new BadRequestException("Please configure and activate a webhook endpoint URL first.");

        string? trackingNumber = null;
        string? currentStatus = "InTransit";
        if (parcelId.HasValue)
        {
            var order = await merchantOrders.GetMerchantOrderAsync(merchantId, parcelId.Value, ct)
                ?? throw new NotFoundException("Merchant order not found.");
            trackingNumber = order.TrackingNumber;
            currentStatus = order.Status;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var eventId = Guid.NewGuid();
        var payloadJson = BuildPayloadJson(
            eventId,
            "webhook.test",
            now,
            parcelId,
            trackingNumber ?? "SD-TEST-WEBHOOK",
            merchantId,
            previousStatus: null,
            newStatus: currentStatus,
            failureReason: null,
            isTest: true);

        var timestamp = new DateTimeOffset(now, TimeSpan.Zero).ToUnixTimeSeconds();
        var signature = WebhookSignature.ComputeSignature(endpoint.SigningSecret, timestamp, payloadJson);

        var delivery = new WebhookDelivery(
            merchantId,
            endpoint.Id,
            eventId,
            parcelId,
            trackingNumber,
            "webhook.test",
            previousStatus: null,
            newStatus: currentStatus,
            endpoint.Url,
            payloadJson,
            signature,
            DefaultMaxAttempts,
            now);

        await repository.AddDeliveryAsync(delivery, ct);
        await repository.SaveChangesAsync(ct);

        await ExecuteDeliveryAttemptAsync(delivery, endpoint.SigningSecret, ct);
        await repository.SaveChangesAsync(ct);

        return ToDeliveryDto(delivery);
    }

    public async Task<WebhookDeliveryDto> RetryDeliveryAsync(Guid merchantId, Guid deliveryId, CancellationToken ct = default)
    {
        var delivery = await repository.GetDeliveryByIdAsync(deliveryId, ct);
        if (delivery is null || delivery.MerchantId != merchantId)
            throw new NotFoundException("Webhook delivery log entry not found.");

        var endpoint = await EnsureSyncedEndpointAsync(merchantId, ct);
        var targetUrl = !string.IsNullOrWhiteSpace(endpoint?.Url) ? endpoint.Url! : delivery.TargetUrl;
        var secret = endpoint?.SigningSecret ?? string.Empty;
        var now = clock.GetUtcNow().UtcDateTime;
        var timestamp = new DateTimeOffset(now, TimeSpan.Zero).ToUnixTimeSeconds();
        var signature = string.IsNullOrEmpty(secret)
            ? delivery.SignatureHeader
            : WebhookSignature.ComputeSignature(secret, timestamp, delivery.PayloadJson);

        delivery.PrepareManualRetry(targetUrl, signature);
        await ExecuteDeliveryAttemptAsync(delivery, secret, ct, timestampOverride: timestamp);
        await repository.SaveChangesAsync(ct);

        return ToDeliveryDto(delivery);
    }

    public async Task DispatchStatusChangedAsync(ParcelStatusChangedIntegrationEvent evt, CancellationToken ct = default)
    {
        if (evt.MerchantId is null || evt.MerchantId == Guid.Empty)
            return;

        var merchantId = evt.MerchantId.Value;
        if (await repository.ExistsDeliveryForEventAsync(evt.EventId, merchantId, ct))
            return;

        var endpoint = await EnsureSyncedEndpointAsync(merchantId, ct);
        if (endpoint is null || !endpoint.IsActive || string.IsNullOrWhiteSpace(endpoint.Url))
            return;

        var now = clock.GetUtcNow().UtcDateTime;
        var payloadJson = BuildPayloadJson(
            evt.EventId,
            "parcel.status_changed",
            evt.OccurredAtUtc,
            evt.ParcelId,
            evt.TrackingNumber,
            merchantId,
            evt.PreviousStatus,
            evt.NewStatus,
            evt.FailureReason,
            isTest: false);

        var timestamp = new DateTimeOffset(now, TimeSpan.Zero).ToUnixTimeSeconds();
        var signature = WebhookSignature.ComputeSignature(endpoint.SigningSecret, timestamp, payloadJson);

        var delivery = new WebhookDelivery(
            merchantId,
            endpoint.Id,
            evt.EventId,
            evt.ParcelId,
            evt.TrackingNumber,
            "parcel.status_changed",
            evt.PreviousStatus,
            evt.NewStatus,
            endpoint.Url,
            payloadJson,
            signature,
            DefaultMaxAttempts,
            now);

        await repository.AddDeliveryAsync(delivery, ct);
        await repository.SaveChangesAsync(ct);

        await ExecuteDeliveryAttemptAsync(delivery, endpoint.SigningSecret, ct, timestampOverride: timestamp);
        await repository.SaveChangesAsync(ct);
    }

    public async Task<int> ProcessDueRetriesAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var due = await repository.GetDueRetriesAsync(now, batchSize: 25, ct);
        if (due.Count == 0)
            return 0;

        foreach (var delivery in due)
        {
            var endpoint = await EnsureSyncedEndpointAsync(delivery.MerchantId, ct);
            var secret = endpoint?.SigningSecret ?? string.Empty;
            await ExecuteDeliveryAttemptAsync(delivery, secret, ct);
        }

        await repository.SaveChangesAsync(ct);
        return due.Count;
    }

    private async Task<WebhookEndpoint?> EnsureSyncedEndpointAsync(Guid merchantId, CancellationToken ct)
    {
        var endpoint = await repository.GetEndpointByMerchantIdAsync(merchantId, ct);
        if (endpoint is not null)
            return endpoint;

        var target = await merchantAccess.GetWebhookTargetAsync(merchantId, ct);
        if (target is null || string.IsNullOrWhiteSpace(target.WebhookUrl))
            return null;

        var now = clock.GetUtcNow().UtcDateTime;
        var secret = string.IsNullOrWhiteSpace(target.WebhookSecret)
            ? WebhookSignature.GenerateSecret()
            : target.WebhookSecret!;

        endpoint = new WebhookEndpoint(merchantId, target.WebhookUrl, secret, isActive: true, now);
        await repository.AddEndpointAsync(endpoint, ct);
        await repository.SaveChangesAsync(ct);
        return endpoint;
    }

    private async Task ExecuteDeliveryAttemptAsync(
        WebhookDelivery delivery,
        string secret,
        CancellationToken ct,
        long? timestampOverride = null)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var timestamp = timestampOverride ?? new DateTimeOffset(now, TimeSpan.Zero).ToUnixTimeSeconds();
        var signature = string.IsNullOrEmpty(secret)
            ? delivery.SignatureHeader
            : WebhookSignature.ComputeSignature(secret, timestamp, delivery.PayloadJson);

        try
        {
            var client = httpClientFactory.CreateClient("Webhooks");
            using var request = new HttpRequestMessage(HttpMethod.Post, delivery.TargetUrl);
            request.Content = new StringContent(delivery.PayloadJson, Encoding.UTF8, "application/json");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.TryAddWithoutValidation("X-SwiftDrop-Event", delivery.EventType);
            request.Headers.TryAddWithoutValidation("X-SwiftDrop-Delivery", delivery.Id.ToString());
            request.Headers.TryAddWithoutValidation("X-SwiftDrop-Timestamp", timestamp.ToString());
            request.Headers.TryAddWithoutValidation("X-SwiftDrop-Signature", signature);

            using var response = await client.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            var statusCode = (int)response.StatusCode;

            if (response.IsSuccessStatusCode)
            {
                delivery.MarkDelivered(statusCode, body, now);
                logger.LogInformation(
                    "Webhook delivery {DeliveryId} ({EventType}) for parcel {Tracking} succeeded with HTTP {StatusCode}.",
                    delivery.Id, delivery.EventType, delivery.TrackingNumber, statusCode);
                return;
            }

            var retryDelay = GetRetryDelay(delivery.AttemptCount + 1, delivery.MaxAttempts);
            delivery.MarkAttemptFailed(
                statusCode,
                body,
                $"Endpoint responded with HTTP {statusCode}.",
                now,
                retryDelay);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var retryDelay = GetRetryDelay(delivery.AttemptCount + 1, delivery.MaxAttempts);
            delivery.MarkAttemptFailed(
                httpStatusCode: null,
                responseBody: null,
                errorMessage: $"{ex.GetType().Name}: {ex.Message}",
                now,
                retryDelay);
            logger.LogWarning(
                "Webhook delivery {DeliveryId} failed on attempt {Attempt}: {ErrorType}",
                delivery.Id, delivery.AttemptCount, ex.GetType().Name);
        }
    }

    private static TimeSpan? GetRetryDelay(int nextCompletedAttemptCount, int maxAttempts)
    {
        if (nextCompletedAttemptCount >= maxAttempts)
            return null;

        var index = Math.Clamp(nextCompletedAttemptCount - 1, 0, RetryBackoffs.Length - 1);
        return RetryBackoffs[index];
    }

    private static string? NormalizeAndValidateUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        var trimmed = url.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new BadRequestException("Webhook URL must be a valid http:// or https:// URL.");
        }

        return uri.ToString();
    }

    private static string BuildPayloadJson(
        Guid eventId,
        string eventType,
        DateTime occurredAtUtc,
        Guid? parcelId,
        string trackingNumber,
        Guid merchantId,
        string? previousStatus,
        string? newStatus,
        string? failureReason,
        bool isTest) =>
        JsonSerializer.Serialize(new
        {
            eventId,
            eventType,
            occurredAtUtc,
            isTest,
            data = new
            {
                parcelId,
                trackingNumber,
                merchantId,
                previousStatus,
                newStatus,
                failureReason,
            }
        }, JsonSerializerOptions.Web);

    private static WebhookEndpointDto ToEndpointDto(WebhookEndpoint endpoint) =>
        new(
            endpoint.Id,
            endpoint.MerchantId,
            endpoint.Url,
            endpoint.IsActive,
            HasSecret: !string.IsNullOrEmpty(endpoint.SigningSecret),
            SecretPreview: WebhookSignature.MaskSecret(endpoint.SigningSecret),
            SigningSecret: endpoint.SigningSecret,
            endpoint.CreatedAtUtc,
            endpoint.UpdatedAtUtc);

    private static WebhookDeliveryDto ToDeliveryDto(WebhookDelivery d) =>
        new(
            d.Id,
            d.MerchantId,
            d.EventId,
            d.ParcelId,
            d.TrackingNumber,
            d.EventType,
            d.PreviousStatus,
            d.NewStatus,
            d.TargetUrl,
            d.Status,
            d.AttemptCount,
            d.MaxAttempts,
            d.HttpStatusCode,
            d.ResponseBody,
            d.ErrorMessage,
            d.PayloadJson,
            d.SignatureHeader,
            d.CreatedAtUtc,
            d.LastAttemptAtUtc,
            d.NextRetryAtUtc,
            d.DeliveredAtUtc);
}
