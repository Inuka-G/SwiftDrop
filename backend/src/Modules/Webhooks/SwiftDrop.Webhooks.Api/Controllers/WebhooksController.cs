using Asp.Versioning;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SwiftDrop.Merchants.Contracts;
using SwiftDrop.SharedKernel.Authorization;
using SwiftDrop.SharedKernel.Exceptions;
using SwiftDrop.Webhooks.Business.Services;
using SwiftDrop.Webhooks.Contracts;

namespace SwiftDrop.Webhooks.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v1/webhooks")]
[EnableRateLimiting("general")]
[Produces("application/json")]
public sealed class WebhooksController(
    IWebhookService webhookService,
    IMerchantAccess merchantAccess) : ControllerBase
{
    [HttpGet("endpoint")]
    [ProducesResponseType<WebhookEndpointDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<WebhookEndpointDto>> GetEndpoint(
        [FromHeader(Name = "X-Api-Key")] string? apiKey,
        CancellationToken ct)
    {
        var merchantId = await RequireMerchantIdAsync(apiKey, ct);
        return Ok(await webhookService.GetEndpointAsync(merchantId, ct));
    }

    [HttpPut("endpoint")]
    [ProducesResponseType<WebhookEndpointDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<WebhookEndpointDto>> UpsertEndpoint(
        [FromHeader(Name = "X-Api-Key")] string? apiKey,
        [FromBody] UpsertWebhookEndpointRequest request,
        CancellationToken ct)
    {
        var merchantId = await RequireMerchantIdAsync(apiKey, ct);
        return Ok(await webhookService.UpsertEndpointAsync(merchantId, request, ct));
    }

    [HttpPost("endpoint/rotate-secret")]
    [ProducesResponseType<WebhookEndpointDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<WebhookEndpointDto>> RotateSecret(
        [FromHeader(Name = "X-Api-Key")] string? apiKey,
        CancellationToken ct)
    {
        var merchantId = await RequireMerchantIdAsync(apiKey, ct);
        return Ok(await webhookService.RotateSecretAsync(merchantId, ct));
    }

    [HttpPost("test")]
    [ProducesResponseType<WebhookDeliveryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WebhookDeliveryDto>> SendTestWebhook(
        [FromHeader(Name = "X-Api-Key")] string? apiKey,
        [FromBody] SendTestWebhookRequest? request,
        CancellationToken ct)
    {
        var merchantId = await RequireMerchantIdAsync(apiKey, ct);
        return Ok(await webhookService.SendTestWebhookAsync(merchantId, request?.ParcelId, ct));
    }

    [HttpGet("deliveries")]
    [ProducesResponseType<WebhookDeliveriesPage>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<WebhookDeliveriesPage>> ListDeliveries(
        [FromHeader(Name = "X-Api-Key")] string? apiKey,
        CancellationToken ct,
        [FromQuery] Guid? parcelId = null,
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25)
    {
        var merchantId = await RequireMerchantIdAsync(apiKey, ct);
        return Ok(await webhookService.ListDeliveriesAsync(merchantId, parcelId, status, page, pageSize, ct));
    }

    [HttpGet("orders/{parcelId:guid}/deliveries")]
    [ProducesResponseType<WebhookDeliveriesPage>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<WebhookDeliveriesPage>> ListOrderDeliveries(
        Guid parcelId,
        [FromHeader(Name = "X-Api-Key")] string? apiKey,
        CancellationToken ct,
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25)
    {
        var merchantId = await RequireMerchantIdAsync(apiKey, ct);
        return Ok(await webhookService.ListDeliveriesAsync(merchantId, parcelId, status, page, pageSize, ct));
    }

    [HttpPost("deliveries/{deliveryId:guid}/retry")]
    [ProducesResponseType<WebhookDeliveryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WebhookDeliveryDto>> RetryDelivery(
        Guid deliveryId,
        [FromHeader(Name = "X-Api-Key")] string? apiKey,
        CancellationToken ct)
    {
        var merchantId = await RequireMerchantIdAsync(apiKey, ct);
        return Ok(await webhookService.RetryDeliveryAsync(merchantId, deliveryId, ct));
    }

    private async Task<Guid> RequireMerchantIdAsync(string? apiKey, CancellationToken ct)
    {
        if (Request.Headers.TryGetValue("X-Api-Key", out var values))
        {
            var merchant = values.Count == 1 && !string.IsNullOrWhiteSpace(apiKey)
                ? await merchantAccess.ValidateApiKeyAsync(apiKey, ct)
                : null;
            if (merchant is not { IsActive: true } || merchant.MerchantId == Guid.Empty)
                throw new UnauthorizedException("A valid merchant API key is required.");

            return merchant.MerchantId;
        }

        if (User.Identity?.IsAuthenticated != true || User.GetUserId() is not { } userId
            || User.HasClaim(claim => claim.Type is "client_id" or "merchant_id"))
            throw new UnauthorizedException("A valid merchant API key or browser login is required.");

        var approved = await merchantAccess.GetApprovedMerchantByUserIdAsync(userId, ct);
        if (approved is not { IsActive: true } || approved.MerchantId == Guid.Empty)
            throw new ForbiddenException("An approved merchant profile is required.");

        return approved.MerchantId;
    }
}
