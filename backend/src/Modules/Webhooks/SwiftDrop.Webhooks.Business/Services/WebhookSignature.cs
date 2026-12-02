using System.Security.Cryptography;
using System.Text;

namespace SwiftDrop.Webhooks.Business.Services;

public static class WebhookSignature
{
    public static string GenerateSecret()
    {
        var bytes = RandomNumberGenerator.GetBytes(24);
        return $"whsec_{Convert.ToHexString(bytes).ToLowerInvariant()}";
    }

    public static string ComputeSignature(string secret, long timestampUnixSeconds, string payloadJson)
    {
        var signedPayload = $"{timestampUnixSeconds}.{payloadJson}";
        var keyBytes = Encoding.UTF8.GetBytes(secret);
        var payloadBytes = Encoding.UTF8.GetBytes(signedPayload);
        var hash = HMACSHA256.HashData(keyBytes, payloadBytes);
        return $"sha256={Convert.ToHexString(hash).ToLowerInvariant()}";
    }

    public static string MaskSecret(string secret)
    {
        if (string.IsNullOrEmpty(secret))
            return string.Empty;

        if (secret.Length <= 10)
            return new string('•', secret.Length);

        return $"{secret[..6]}••••••••{secret[^4..]}";
    }
}
