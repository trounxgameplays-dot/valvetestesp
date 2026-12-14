using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using ProjectB.Contracts;

namespace ProjectB.Overlay;

/// <summary>
/// Receives the dedicated-server feed. Local mode binds to loopback.
/// Private-network mode binds to one explicitly selected interface and accepts
/// traffic only from the configured dedicated-server IPv4 address.
/// </summary>
public sealed class BotEspHttpReceiver : IAsyncDisposable
{
    public const int DefaultPort = 5106;

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly IPAddress _bindAddress;
    private readonly IPAddress? _allowedRemoteAddress;
    private Task? _loop;
    private string _expectedToken = string.Empty;

    public BotEspHttpReceiver(IPAddress bindAddress, IPAddress? allowedRemoteAddress)
    {
        ArgumentNullException.ThrowIfNull(bindAddress);

        if (bindAddress.AddressFamily != AddressFamily.InterNetwork ||
            IPAddress.Any.Equals(bindAddress) ||
            IPAddress.Broadcast.Equals(bindAddress))
        {
            throw new ArgumentException("O receiver deve usar um IPv4 específico, nunca 0.0.0.0 ou broadcast.", nameof(bindAddress));
        }

        var localMode = IPAddress.IsLoopback(bindAddress);
        if (!localMode && (!BotEspNetworkSettings.IsPrivateOrVpnIPv4(bindAddress) ||
                           allowedRemoteAddress is null))
        {
            throw new ArgumentException("A escuta remota exige um IP privado/VPN específico e um IP de origem autorizado.", nameof(bindAddress));
        }

        if (allowedRemoteAddress is not null &&
            !BotEspNetworkSettings.IsPrivateOrVpnIPv4(allowedRemoteAddress))
        {
            throw new ArgumentException("O IP autorizado do servidor deve ser privado/VPN.", nameof(allowedRemoteAddress));
        }

        _bindAddress = bindAddress;
        _allowedRemoteAddress = allowedRemoteAddress;
        _listener = new TcpListener(bindAddress, DefaultPort);
    }

    public Task StartAsync(string expectedToken, Func<string, Task<bool>> onPayload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedToken);
        ArgumentNullException.ThrowIfNull(onPayload);
        if (expectedToken.Length < 32)
            throw new ArgumentException("Bot ESP token must contain at least 32 characters.", nameof(expectedToken));

        _expectedToken = expectedToken;
        _listener.Start(16);
        _loop = AcceptLoopAsync(onPayload, _shutdown.Token);
        return Task.CompletedTask;
    }

    private async Task AcceptLoopAsync(Func<string, Task<bool>> onPayload, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            _ = HandleClientAsync(client, onPayload, cancellationToken);
        }
    }

    private async Task HandleClientAsync(
        TcpClient client,
        Func<string, Task<bool>> onPayload,
        CancellationToken cancellationToken)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 3000;
                client.SendTimeout = 3000;
                await using var stream = client.GetStream();

                if (!IsAllowedSource(client))
                {
                    await RespondAsync(stream, 403, "Forbidden", cancellationToken);
                    return;
                }

                var header = new MemoryStream();
                var one = new byte[1];
                var terminatorFound = false;
                while (header.Length < 16_384)
                {
                    var read = await stream.ReadAsync(one.AsMemory(0, 1), cancellationToken);
                    if (read == 0)
                        return;
                    header.WriteByte(one[0]);
                    var bytes = header.GetBuffer();
                    var length = (int)header.Length;
                    if (length >= 4 &&
                        bytes[length - 4] == 13 && bytes[length - 3] == 10 &&
                        bytes[length - 2] == 13 && bytes[length - 1] == 10)
                    {
                        terminatorFound = true;
                        break;
                    }
                }

                if (!terminatorFound)
                {
                    await RespondAsync(stream, 413, "Payload Too Large", cancellationToken);
                    return;
                }

                var lines = Encoding.ASCII.GetString(header.ToArray())
                    .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length == 0)
                {
                    await RespondAsync(stream, 400, "Bad Request", cancellationToken);
                    return;
                }

                var requestParts = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (requestParts.Length != 3 ||
                    !string.Equals(requestParts[0], "POST", StringComparison.Ordinal) ||
                    !string.Equals(requestParts[1], "/bot-esp", StringComparison.Ordinal) ||
                    !requestParts[2].StartsWith("HTTP/1.", StringComparison.Ordinal))
                {
                    await RespondAsync(stream, 404, "Not Found", cancellationToken);
                    return;
                }

                var authorization = lines.FirstOrDefault(line =>
                    line.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase));
                var suppliedToken = authorization is null
                    ? string.Empty
                    : authorization[(authorization.IndexOf(':') + 1)..].Trim();
                if (!suppliedToken.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ||
                    !TokenMatches(suppliedToken[7..].Trim(), _expectedToken))
                {
                    await RespondAsync(stream, 401, "Unauthorized", cancellationToken);
                    return;
                }

                var contentLengthLine = lines.FirstOrDefault(line =>
                    line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
                if (contentLengthLine is null ||
                    !int.TryParse(contentLengthLine[(contentLengthLine.IndexOf(':') + 1)..].Trim(), out var contentLength) ||
                    contentLength is < 2 or > 256_000)
                {
                    await RespondAsync(stream, 413, "Payload Too Large", cancellationToken);
                    return;
                }

                if (lines.Any(line => line.StartsWith("Transfer-Encoding:", StringComparison.OrdinalIgnoreCase)))
                {
                    await RespondAsync(stream, 400, "Bad Request", cancellationToken);
                    return;
                }

                var body = new byte[contentLength];
                var offset = 0;
                while (offset < body.Length)
                {
                    var read = await stream.ReadAsync(body.AsMemory(offset), cancellationToken);
                    if (read == 0)
                        return;
                    offset += read;
                }

                var accepted = await onPayload(Encoding.UTF8.GetString(body));
                await RespondAsync(
                    stream,
                    accepted ? 200 : 400,
                    accepted ? "OK" : "Bad Request",
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (IOException)
            {
            }
            catch (SocketException)
            {
            }
            catch (Exception)
            {
                try
                {
                    await using var stream = client.GetStream();
                    await RespondAsync(stream, 400, "Bad Request", CancellationToken.None);
                }
                catch
                {
                    // A malformed request must not terminate the receiver.
                }
            }
        }
    }

    private bool IsAllowedSource(TcpClient client)
    {
        if (client.Client.RemoteEndPoint is not IPEndPoint remote)
            return false;

        var address = remote.Address.IsIPv4MappedToIPv6
            ? remote.Address.MapToIPv4()
            : remote.Address;

        return _allowedRemoteAddress is null
            ? IPAddress.IsLoopback(address)
            : address.Equals(_allowedRemoteAddress);
    }

    private static bool TokenMatches(string supplied, string expected)
    {
        var suppliedBytes = Encoding.UTF8.GetBytes(supplied);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        return suppliedBytes.Length == expectedBytes.Length &&
               CryptographicOperations.FixedTimeEquals(suppliedBytes, expectedBytes);
    }

    private static async Task RespondAsync(
        NetworkStream stream,
        int status,
        string reason,
        CancellationToken cancellationToken)
    {
        var response = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status} {reason}\r\nContent-Length: 0\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n");
        await stream.WriteAsync(response, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _shutdown.Cancel();
        _listener.Stop();
        if (_loop is not null)
        {
            try { await _loop; }
            catch (OperationCanceledException) { }
        }
        _shutdown.Dispose();
    }
}
