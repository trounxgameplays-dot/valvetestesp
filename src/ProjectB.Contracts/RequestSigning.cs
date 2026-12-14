using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ProjectB.Contracts;

/// <summary>Creates and verifies HMAC signatures for dedicated-server adapter requests.</summary>
public static class RequestSigning
{
    public static string CreateSignature(
        string secret,
        long timestampUnixSeconds,
        string nonce,
        string method,
        string pathAndQuery,
        string serverId,
        ReadOnlySpan<byte> body)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);
        ArgumentException.ThrowIfNullOrWhiteSpace(nonce);
        ArgumentException.ThrowIfNullOrWhiteSpace(method);
        ArgumentException.ThrowIfNullOrWhiteSpace(pathAndQuery);
        ArgumentException.ThrowIfNullOrWhiteSpace(serverId);

        var timestamp = timestampUnixSeconds.ToString(CultureInfo.InvariantCulture);
        var bodyHash = Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant();
        var canonical = string.Concat(
            timestamp, "\n", nonce, "\n", method.ToUpperInvariant(), "\n",
            pathAndQuery, "\n", serverId, "\n", bodyHash);

        var digest = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(digest).ToLowerInvariant();
    }

    public static bool VerifySignature(
        string secret,
        long timestampUnixSeconds,
        string nonce,
        string method,
        string pathAndQuery,
        string serverId,
        ReadOnlySpan<byte> body,
        string suppliedSignature)
    {
        if (string.IsNullOrWhiteSpace(suppliedSignature) || suppliedSignature.Length != 64)
            return false;

        byte[] supplied;
        try { supplied = Convert.FromHexString(suppliedSignature); }
        catch (FormatException) { return false; }

        var expected = Convert.FromHexString(CreateSignature(
            secret, timestampUnixSeconds, nonce, method, pathAndQuery, serverId, body));
        return supplied.Length == expected.Length &&
               CryptographicOperations.FixedTimeEquals(supplied, expected);
    }
}
