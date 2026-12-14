namespace Wgnest.Tunnel.Native;

public sealed record WireGuardNativeConfiguration(
    WireGuardInterface Interface,
    WireGuardPeer[] Peers,
    WireGuardAllowedIp[][] AllowedIPs);
