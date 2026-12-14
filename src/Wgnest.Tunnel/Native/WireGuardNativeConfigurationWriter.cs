using System.Runtime.InteropServices;

namespace Wgnest.Tunnel.Native;

public static class WireGuardNativeConfigurationWriter
{
    public static int GetRequiredSize(
        WireGuardNativeConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        WireGuardNativeAbi.Verify();
        Validate(configuration);

        var interfaceSize = Marshal.SizeOf<WireGuardInterface>();
        var peerSize = Marshal.SizeOf<WireGuardPeer>();
        var allowedIpSize = Marshal.SizeOf<WireGuardAllowedIp>();

        return interfaceSize +
               configuration.Peers.Length * peerSize +
               configuration.AllowedIPs.Sum(allowed => allowed.Length) *
               allowedIpSize;
    }

    public static unsafe int Write(
        WireGuardNativeConfiguration configuration,
        out nint buffer)
    {
        var size = GetRequiredSize(configuration);
        buffer = Marshal.AllocHGlobal(size);

        var cursor = (byte*)buffer;
        var interfaceValue = configuration.Interface;
        interfaceValue.PeersCount = (uint)configuration.Peers.Length;
        *(WireGuardInterface*)cursor = interfaceValue;
        cursor += sizeof(WireGuardInterface);

        for (var peerIndex = 0;
             peerIndex < configuration.Peers.Length;
             peerIndex++)
        {
            var peer = configuration.Peers[peerIndex];
            var allowedIPs = configuration.AllowedIPs[peerIndex];
            peer.AllowedIPsCount = (uint)allowedIPs.Length;
            *(WireGuardPeer*)cursor = peer;
            cursor += sizeof(WireGuardPeer);

            foreach (var allowedIp in allowedIPs)
            {
                *(WireGuardAllowedIp*)cursor = allowedIp;
                cursor += sizeof(WireGuardAllowedIp);
            }
        }

        var written = (int)(cursor - (byte*)buffer);
        if (written != size)
        {
            Marshal.FreeHGlobal(buffer);
            throw new InvalidOperationException(
                $"WireGuard native configuration writer size mismatch: " +
                $"expected {size}, wrote {written}.");
        }

        return written;
    }

    private static void Validate(WireGuardNativeConfiguration configuration)
    {
        if (configuration.Peers is null ||
            configuration.AllowedIPs is null ||
            configuration.Peers.Length != configuration.AllowedIPs.Length)
        {
            throw new ArgumentException(
                "Peers and AllowedIPs arrays must have the same length.",
                nameof(configuration));
        }
    }
}
