using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SwiftDrop.Merchants.Contracts;
using SwiftDrop.Parcels.Api.Services;
using SwiftDrop.Parcels.Business.Services;
using SwiftDrop.Parcels.Contracts.Dtos;
using SwiftDrop.SharedKernel.Authorization;
using SwiftDrop.SharedKernel.Exceptions;

namespace SwiftDrop.Parcels.Api.Controllers;

[ApiController]
[Route("api/v1/merchant/orders")]
[Produces("application/json")]
public sealed class MerchantOrdersController(
    IMerchantAccess merchantAccess,
    IParcelService parcelService,
    IValidator<CreateParcelRequest> validator) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<ParcelCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Create([FromHeader(Name = "X-Api-Key")] string? apiKey,
        CreateParcelRequest request, CancellationToken ct)
    {
        var merchant = string.IsNullOrWhiteSpace(apiKey) ? null : await merchantAccess.ValidateApiKeyAsync(apiKey, ct);
        if (merchant is not { IsActive: true } || merchant.MerchantId == Guid.Empty)
            throw new UnauthorizedException("A valid merchant API key is required.");

        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            throw new BadRequestException(string.Join(" ", validation.Errors.Select(e => e.ErrorMessage)));

        var response = await parcelService.CreateMerchantParcelAsync(merchant.MerchantId, request, ct);
        return CreatedAtAction(nameof(ParcelsController.Track), "Parcels",
            new { trackingNumber = response.TrackingNumber }, response);
    }

    [HttpPost("portal")]
    [Authorize]
    [ProducesResponseType<ParcelCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> CreateFromPortal([FromBody] CreateParcelRequest request, CancellationToken ct)
    {
        var merchantId = await RequireBrowserMerchantIdAsync(ct);

        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            throw new BadRequestException(string.Join(" ", validation.Errors.Select(e => e.ErrorMessage)));

        var response = await parcelService.CreateMerchantParcelAsync(merchantId, request, ct);
        return CreatedAtAction(nameof(ParcelsController.Track), "Parcels",
            new { trackingNumber = response.TrackingNumber }, response);
    }

    [HttpGet("{id:guid}/receipt")]
    [Authorize]
    [Produces("application/pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadReceipt(Guid id, CancellationToken ct)
    {
        var merchantId = await RequireBrowserMerchantIdAsync(ct);
        var details = await parcelService.GetMerchantReceiptDetailsAsync(id, merchantId, ct);
        if (details is null)
            return NotFound(new { message = "Parcel receipt not found." });

        var pdfBytes = ReceiptPdfGenerator.Generate(details);
        return File(pdfBytes, "application/pdf", $"SwiftDrop-Receipt-{details.TrackingNumber}.pdf");
    }

    private async Task<Guid> RequireBrowserMerchantIdAsync(CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated != true || User.GetUserId() is not { } userId
            || User.HasClaim(claim => claim.Type is "client_id" or "merchant_id"))
            throw new UnauthorizedException("A valid merchant browser login is required.");

        var merchant = await merchantAccess.GetApprovedMerchantByUserIdAsync(userId, ct);
        if (merchant is not { IsActive: true } || merchant.MerchantId == Guid.Empty)
            throw new ForbiddenException("An approved merchant profile is required.");

        return merchant.MerchantId;
    }
}
