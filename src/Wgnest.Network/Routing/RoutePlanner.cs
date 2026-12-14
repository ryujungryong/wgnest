using System.Net;

namespace Wgnest.Network.Routing;

public static class RoutePlanner
{
    public static IReadOnlyList<RouteEntry> Build(RouteConfiguration configuration)
    {
        configuration.Validate();

        return
        [
            // Install the endpoint exception first so the encrypted outer
            // packets keep using the physical interface while the /1 pair is
            // being installed.
            new RouteEntry(
                configuration.ServerEndpointAddress,
                32,
                configuration.PhysicalNextHop,
                configuration.PhysicalInterfaceLuid,
                configuration.PhysicalInterfaceIndex,
                configuration.PhysicalMetric),
            // The /1 pair covers all of IPv4 without replacing the physical default
            // route. It is intentionally not 0.0.0.0/0.
            new RouteEntry(
                IPAddress.Parse("0.0.0.0"),
                1,
                IPAddress.Any,
                configuration.TunnelInterfaceLuid,
                configuration.TunnelInterfaceIndex,
                configuration.TunnelMetric),
            new RouteEntry(
                IPAddress.Parse("128.0.0.0"),
                1,
                IPAddress.Any,
                configuration.TunnelInterfaceLuid,
                configuration.TunnelInterfaceIndex,
                configuration.TunnelMetric)
        ];
    }
}
