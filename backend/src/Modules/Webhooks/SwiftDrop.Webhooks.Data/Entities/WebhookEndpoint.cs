using SwiftDrop.SharedKernel.Abstractions;

namespace SwiftDrop.Webhooks.Data.Entities;

public sealed class WebhookEndpoint : BaseEntity
{
    private WebhookEndpoint() { }

    public WebhookEndpoint(Guid merchantId, string? url, string signingSecret, bool isActive, DateTime nowUtc)
    {
        MerchantId = merchantId;
        Url = NormalizeUrl(url);
        SigningSecret = signingSecret;
        IsActive = isActive && Url is not null;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid MerchantId { get; private set; }
    public string? Url { get; private set; }
    public string SigningSecret { get; private set; } = default!;
    public bool IsActive { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public void Update(string? url, bool isActive, DateTime nowUtc)
    {
        Url = NormalizeUrl(url);
        IsActive = isActive && Url is not null;
        UpdatedAtUtc = nowUtc;
    }

    public void RotateSecret(string signingSecret, DateTime nowUtc)
    {
        SigningSecret = signingSecret;
        UpdatedAtUtc = nowUtc;
    }

    private static string? NormalizeUrl(string? url) =>
        string.IsNullOrWhiteSpace(url) ? null : url.Trim();
}
