using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using ProjectB.Contracts;

namespace ProjectB.Telemetry.Api;

public sealed record ApiSecurityOptions(
    string ServerId,
    string OperatorToken,
    string ReaderToken,
    string ServerToken,
    string SigningSecret)
{
    public static ApiSecurityOptions FromEnvironment()
    {
        var serverId = Required("PROJECTB_SERVER_ID");
        if (serverId.Length > 80)
            throw new InvalidOperationException("PROJECTB_SERVER_ID must be at most 80 characters.");

        var secrets = new[]
        {
            ("PROJECTB_API_TOKEN", Required("PROJECTB_API_TOKEN")),
            ("PROJECTB_READER_TOKEN", Required("PROJECTB_READER_TOKEN")),
            ("PROJECTB_SERVER_TOKEN", Required("PROJECTB_SERVER_TOKEN")),
            ("PROJECTB_SIGNING_SECRET", Required("PROJECTB_SIGNING_SECRET"))
        };

        foreach (var (name, value) in secrets)
            if (value.Length < 32)
                throw new InvalidOperationException($"{name} must contain at least 32 characters.");

        for (var i = 0; i < secrets.Length; i++)
        for (var j = i + 1; j < secrets.Length; j++)
            if (string.Equals(secrets[i].Item2, secrets[j].Item2, StringComparison.Ordinal))
                throw new InvalidOperationException($"{secrets[i].Item1} and {secrets[j].Item1} must be different secrets.");

        return new ApiSecurityOptions(
            serverId, secrets[0].Item2, secrets[1].Item2, secrets[2].Item2, secrets[3].Item2);
    }

    private static string Required(string name)
    {
        var value = Environment.GetEnvironmentVariable(name)?.Trim();
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"Set {name} before starting the Project B API.");
        return value;
    }
}

public sealed class ProjectBApiSecurityMiddleware(
    RequestDelegate next,
    ApiSecurityOptions options,
    SqliteTelemetryDatabase database)
{
    private static readonly TimeSpan MaximumClockSkew = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan NonceLifetime = TimeSpan.FromMinutes(3);

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        var isApi = path.StartsWithSegments("/api");
        var isHub = path.StartsWithSegments("/hubs/telemetry");
        if (!isApi && !isHub)
        {
            await next(context);
            return;
        }

        var remoteAddress = context.Connection.RemoteIpAddress;
        if (!context.Request.IsHttps && remoteAddress is not null && !IPAddress.IsLoopback(remoteAddress))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new { error = "https_required_for_remote_api_requests" });
            return;
        }

        var suppliedToken = ReadBearerToken(context.Request);
        var snapshotIngest = HttpMethods.IsPost(context.Request.Method) &&
                             string.Equals(path.Value, "/api/v1/snapshot", StringComparison.Ordinal);
        var eventIngest = HttpMethods.IsPost(context.Request.Method) &&
                          string.Equals(path.Value, "/api/v1/events/batch", StringComparison.Ordinal);
        var adapterIngest = snapshotIngest || eventIngest;

        if (adapterIngest)
        {
            if (!TokenMatches(suppliedToken, options.ServerToken))
            {
                await Unauthorized(context, "server_authentication_required");
                return;
            }

            if (!await VerifyAdapterSignatureAsync(context))
            {
                await Unauthorized(context, "invalid_or_replayed_server_signature");
                return;
            }
        }
        else if (isHub)
        {
            // SignalR negotiate uses POST, but the hub itself only distributes read-only telemetry.
            if (!TokenMatches(suppliedToken, options.ReaderToken) &&
                !TokenMatches(suppliedToken, options.OperatorToken))
            {
                await Unauthorized(context, "reader_or_operator_authentication_required");
                return;
            }
        }
        else
        {
            var operatorOnlyRead =
                string.Equals(path.Value, "/api/v1/storage", StringComparison.Ordinal) ||
                string.Equals(path.Value, "/api/v1/audit", StringComparison.Ordinal) ||
                path.StartsWithSegments("/api/v1/exports");
            var requiresOperator = !HttpMethods.IsGet(context.Request.Method) || operatorOnlyRead;
            var authorized = requiresOperator
                ? TokenMatches(suppliedToken, options.OperatorToken)
                : TokenMatches(suppliedToken, options.ReaderToken) ||
                  TokenMatches(suppliedToken, options.OperatorToken);

            if (!authorized)
            {
                await Unauthorized(context, requiresOperator
                    ? "operator_authentication_required"
                    : "reader_or_operator_authentication_required");
                return;
            }
        }

        await next(context);
    }

    private async Task<bool> VerifyAdapterSignatureAsync(HttpContext context)
    {
        var serverId = context.Request.Headers["X-ProjectB-ServerId"].ToString();
        if (!string.Equals(serverId, options.ServerId, StringComparison.Ordinal))
            return false;

        var timestampText = context.Request.Headers["X-ProjectB-Timestamp"].ToString();
        var nonce = context.Request.Headers["X-ProjectB-Nonce"].ToString();
        var signature = context.Request.Headers["X-ProjectB-Signature"].ToString();
        if (!long.TryParse(timestampText, NumberStyles.None, CultureInfo.InvariantCulture, out var timestamp) ||
            nonce.Length is < 16 or > 80 ||
            nonce.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-') ||
            signature.Length != 64)
            return false;

        DateTimeOffset requestTime;
        try { requestTime = DateTimeOffset.FromUnixTimeSeconds(timestamp); }
        catch (ArgumentOutOfRangeException) { return false; }

        var now = DateTimeOffset.UtcNow;
        if ((now - requestTime).Duration() > MaximumClockSkew)
            return false;

        using var buffer = new MemoryStream();
        await context.Request.Body.CopyToAsync(buffer, context.RequestAborted);
        if (buffer.Length > 1_048_576)
            return false;

        var body = buffer.ToArray();
        context.Request.Body = new MemoryStream(body);
        var pathAndQuery = string.Concat(context.Request.Path.Value, context.Request.QueryString.Value);
        if (!RequestSigning.VerifySignature(
                options.SigningSecret, timestamp, nonce, context.Request.Method,
                pathAndQuery, serverId, body, signature))
            return false;

        return database.TryRegisterRequestNonce(serverId, nonce, now.Add(NonceLifetime), now);
    }

    private static string ReadBearerToken(HttpRequest request)
    {
        var header = request.Headers["Authorization"].ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? header[7..].Trim()
            : string.Empty;
    }

    private static bool TokenMatches(string supplied, string expected)
    {
        var suppliedBytes = Encoding.UTF8.GetBytes(supplied);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        return suppliedBytes.Length == expectedBytes.Length &&
               CryptographicOperations.FixedTimeEquals(suppliedBytes, expectedBytes);
    }

    private static async Task Unauthorized(HttpContext context, string error)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new { error });
    }
}
