using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Wgnest.Tunnel.Native;

public static class WireGuardNativeConfigurationTranslator
{
    public static unsafe WireGuardNativeConfiguration Translate(
        TunnelConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        WireGuardNativeAbi.Verify();

        var privateKey = WireGuardKeyCodec.Decode(
            configuration.PrivateKey,
            "PrivateKey");
        var publicKey = WireGuardKeyCodec.Decode(
            configuration.ServerPublicKey,
            "PublicKey");

        var interfaceValue = new WireGuardInterface
        {
            Flags = WireGuardInterfaceFlags.HasPrivateKey |
                    WireGuardInterfaceFlags.ReplacePeers,
            ListenPort = 0,
            PeersCount = 1
        };
        CopyKey(privateKey, interfaceValue.PrivateKey);

        var peerFlags = WireGuardPeerFlags.HasPublicKey |
                        WireGuardPeerFlags.HasEndpoint |
                        WireGuardPeerFlags.ReplaceAllowedIPs;

        byte[]? presharedKey = null;
        if (!string.IsNullOrWhiteSpace(configuration.PresharedKey))
        {
            presharedKey = WireGuardKeyCodec.Decode(
                configuration.PresharedKey,
                "PresharedKey");
            peerFlags |= WireGuardPeerFlags.HasPresharedKey;
        }

        if (configuration.PersistentKeepalive > 0)
        {
            peerFlags |= WireGuardPeerFlags.HasPersistentKeepalive;
        }

        var peer = new WireGuardPeer
        {
            Flags = peerFlags,
            Reserved = 0,
            PersistentKeepalive = configuration.PersistentKeepalive,
            Endpoint = BuildEndpoint(configuration.ServerEndpoint)
        };
        CopyKey(publicKey, peer.PublicKey);

        if (presharedKey is not null)
        {
            CopyKey(presharedKey, peer.PresharedKey);
        }

        var allowedIpSources = configuration.AllowedIPs.Count > 0
            ? configuration.AllowedIPs
            : ["0.0.0.0/0"];
        var allowedIPs = allowedIpSources
            .Select(value => WireGuardAllowedIpParser.Parse(value))
            .ToArray();
        peer.AllowedIPsCount = (uint)allowedIPs.Length;

        return new WireGuardNativeConfiguration(
            interfaceValue,
            [peer],
            [allowedIPs]);
    }

    private static unsafe void CopyKey(
        byte[] source,
        byte* destination)
    {
        try
        {
            Marshal.Copy(source, 0, (nint)destination, source.Length);
        }
        finally
        {
            Array.Clear(source);
        }
    }

    private static SockaddrInet BuildEndpoint(string endpointText)
    {
        var endpoint = WireGuardEndpointParser.Parse(endpointText);
        var address = ResolveHost(endpoint.Host);
        var bytes = address.GetAddressBytes();
        var sockaddr = new SockaddrInet
        {
            Family = (ushort)address.AddressFamily,
            Port = (ushort)(((endpoint.Port & 0xFF) << 8) |
                            ((endpoint.Port >> 8) & 0xFF))
        };

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            sockaddr.V4Address = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        }
        else
        {
            if (address.ScopeId is < 0 or > uint.MaxValue)
            {
                throw new WireGuardConfigurationException(
                    $"Endpoint scope id {address.ScopeId} is outside the " +
                    "32-bit range supported by WIREGUARD_PEER.",
                    "Endpoint");
            }

            sockaddr.ScopeId = (uint)address.ScopeId;
            unsafe
            {
                for (var index = 0; index < bytes.Length; index++)
                {
                    sockaddr.V6Address.Bytes[index] = bytes[index];
                }
            }
        }

        return sockaddr;
    }

    private static IPAddress ResolveHost(string host)
    {
        if (IPAddress.TryParse(host, out var literal))
        {
            return literal.AddressFamily is AddressFamily.InterNetwork or
                   AddressFamily.InterNetworkV6
                ? literal
                : throw new WireGuardConfigurationException(
                    $"Endpoint '{host}' is not an IPv4 or IPv6 address.",
                    "Endpoint");
        }

        IPAddress[] addresses;
        try
        {
            addresses = Dns.GetHostAddresses(host);
        }
        catch (SocketException exception)
        {
            throw new WireGuardConfigurationException(
                $"Endpoint host '{host}' could not be resolved.",
                "Endpoint",
                exception);
        }

        return addresses.FirstOrDefault(
                   address => address.AddressFamily == AddressFamily.InterNetwork) ??
               addresses.FirstOrDefault(
                   address => address.AddressFamily ==
                              AddressFamily.InterNetworkV6) ??
               throw new WireGuardConfigurationException(
                   $"Endpoint host '{host}' did not resolve to IPv4 or IPv6.",
                   "Endpoint");
    }
}
