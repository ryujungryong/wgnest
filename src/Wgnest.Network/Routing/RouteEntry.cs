using System.Net;

namespace Wgnest.Network.Routing;

/// <summary>
/// The exact tuple persisted before a route is created and compared before it is deleted.
/// The interface index is diagnostic only; the LUID is the stable adapter identity.
/// </summary>
public sealed record RouteEntry(
    IPAddress Destination,
    int PrefixLength,
    IPAddress NextHop,
    ulong InterfaceLuid,
    uint InterfaceIndex,
    uint Metric)
{
    public IPAddress Mask => Ipv4Mask.FromPrefixLength(PrefixLength);

    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Destination);
        ArgumentNullException.ThrowIfNull(NextHop);

        if (Destination.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            throw new ArgumentException("Only IPv4 routes are supported.", nameof(Destination));
        }

        if (NextHop.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            throw new ArgumentException("Only IPv4 next hops are supported.", nameof(NextHop));
        }

        if (PrefixLength is < 0 or > 32)
        {
            throw new ArgumentOutOfRangeException(nameof(PrefixLength));
        }

        if (InterfaceLuid == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(InterfaceLuid));
        }
    }
}
