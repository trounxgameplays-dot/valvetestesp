using System.Net;
using System.Net.Sockets;

namespace ProjectB.Contracts;

/// <summary>
/// Network settings for the local Bot ESP receiver.
/// Remote mode is restricted to a specifically bound private/VPN interface and
/// a single expected server source address. The transport itself is plain HTTP,
/// so remote mode must run inside an encrypted VPN tunnel or isolated lab LAN.
/// </summary>
public sealed record BotEspNetworkSettings
{
    public string Mode { get; init; } = "local";
    public string ServerIp { get; init; } = "127.0.0.1";
    public string OverlayIp { get; init; } = "127.0.0.1";

    public bool TryResolve(
        out IPAddress listenAddress,
        out IPAddress? allowedRemoteAddress,
        out string endpoint,
        out string error)
    {
        listenAddress = IPAddress.Loopback;
        allowedRemoteAddress = null;
        endpoint = "http://127.0.0.1:5106/";
        error = string.Empty;

        if (string.Equals(Mode, "local", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!string.Equals(Mode, "private-network", StringComparison.OrdinalIgnoreCase))
        {
            error = "Selecione o modo local ou rede privada/VPN.";
            return false;
        }

        if (!TryParseIPv4(ServerIp, out var serverAddress) ||
            !IsPrivateOrVpnIPv4(serverAddress))
        {
            error = "Informe o IPv4 privado/VPN do servidor dedicado.";
            return false;
        }

        if (!TryParseIPv4(OverlayIp, out var overlayAddress) ||
            !IsPrivateOrVpnIPv4(overlayAddress))
        {
            error = "Informe o IPv4 privado/VPN deste computador (overlay).";
            return false;
        }

        if (serverAddress.Equals(overlayAddress))
        {
            error = "Os IPs do servidor e do overlay são iguais. Use o modo local ou informe os dois endereços corretos.";
            return false;
        }

        listenAddress = overlayAddress;
        allowedRemoteAddress = serverAddress;
        endpoint = $"http://{overlayAddress}:5106/";
        return true;
    }

    public static bool IsPrivateOrVpnIPv4(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
            return false;

        var bytes = address.GetAddressBytes();

        // RFC 1918 private ranges plus 100.64.0.0/10 commonly used by VPN overlays.
        return bytes[0] == 10 ||
               (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
               (bytes[0] == 192 && bytes[1] == 168) ||
               (bytes[0] == 100 && bytes[1] is >= 64 and <= 127);
    }

    private static bool TryParseIPv4(string? value, out IPAddress address)
    {
        address = IPAddress.None;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var parts = value.Trim().Split('.');
        if (parts.Length != 4)
            return false;

        var bytes = new byte[4];
        for (var index = 0; index < parts.Length; index++)
        {
            if (!byte.TryParse(parts[index], out bytes[index]))
                return false;
        }

        var parsed = new IPAddress(bytes);
        if (IPAddress.Any.Equals(parsed) || IPAddress.Broadcast.Equals(parsed))
            return false;

        address = parsed;
        return true;
    }
}
