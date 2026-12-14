using System.Net;

namespace Wgnest.Network;

/// <summary>
/// Identity and endpoint information required to install the full-tunnel route set.
/// The tunnel LUID is supplied by the tunnel engine after the Wintun adapter exists;
/// route installation never guesses an adapter by name.
/// </summary>
public sealed record RouteConfiguration(
    ulong TunnelInterfaceLuid,
    uint TunnelInterfaceIndex,
    ulong PhysicalInterfaceLuid,
    uint PhysicalInterfaceIndex,
    IPAddress ServerEndpointAddress,
    IPAddress PhysicalNextHop,
    uint TunnelMetric = 0,
    uint PhysicalMetric = 0)
{
    public void Validate()
    {
        if (TunnelInterfaceLuid == 0)
        {
            throw new ArgumentException(
                "The tunnel interface LUID must be supplied by the tunnel engine.",
                nameof(TunnelInterfaceLuid));
        }

        if (PhysicalInterfaceLuid == 0)
        {
            throw new ArgumentException(
                "The physical interface LUID is required for the server endpoint exception.",
                nameof(PhysicalInterfaceLuid));
        }

        ArgumentNullException.ThrowIfNull(ServerEndpointAddress);
        ArgumentNullException.ThrowIfNull(PhysicalNextHop);

        if (ServerEndpointAddress.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
            ServerEndpointAddress.Equals(IPAddress.Any))
        {
            throw new ArgumentException(
                "The server endpoint must be a usable IPv4 address.",
                nameof(ServerEndpointAddress));
        }

        if (PhysicalNextHop.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            throw new ArgumentException(
                "The physical next hop must be an IPv4 address.",
                nameof(PhysicalNextHop));
        }
    }
}
