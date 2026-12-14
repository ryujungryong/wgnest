using System.Net;

namespace Wgnest.Network;

/// <summary>
/// Complete input for a connect operation: route identity, endpoint exception, and DNS.
/// </summary>
public sealed record NetworkConfiguration(
    ulong TunnelInterfaceLuid,
    uint TunnelInterfaceIndex,
    ulong PhysicalInterfaceLuid,
    uint PhysicalInterfaceIndex,
    IPAddress ServerEndpointAddress,
    IPAddress PhysicalNextHop,
    IReadOnlyList<IPAddress> DnsServers,
    string? EndpointHostName = null,
    uint TunnelMetric = 0,
    uint PhysicalMetric = 0)
{
    public RouteConfiguration ToRouteConfiguration()
        => new(
            TunnelInterfaceLuid,
            TunnelInterfaceIndex,
            PhysicalInterfaceLuid,
            PhysicalInterfaceIndex,
            ServerEndpointAddress,
            PhysicalNextHop,
            TunnelMetric,
            PhysicalMetric);

    public DnsConfiguration ToDnsConfiguration()
        => new(DnsServers, EndpointHostName);

    public void Validate()
    {
        ToRouteConfiguration().Validate();
        ToDnsConfiguration().Validate();
    }
}
