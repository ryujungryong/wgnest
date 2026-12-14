using System.Net;
using Wgnest.Network.Routing;
using Xunit;

namespace Wgnest.Network.Tests;

public sealed class RoutePlannerTests
{
    [Fact]
    public void InstallsEndpointExceptionBeforeHalfSpacePair()
    {
        var routes = RoutePlanner.Build(TestData.RouteConfiguration());

        Assert.Equal(3, routes.Count);
        Assert.DoesNotContain(routes, route => route.PrefixLength == 0);
        Assert.DoesNotContain(
            routes,
            route => route.Destination.Equals(IPAddress.Any) && route.PrefixLength == 0);

        Assert.Equal("203.0.113.10", routes[0].Destination.ToString());
        Assert.Equal(32, routes[0].PrefixLength);
        Assert.Equal("192.168.1.1", routes[0].NextHop.ToString());
        Assert.Equal(TestData.PhysicalInterfaceLuid, routes[0].InterfaceLuid);
        Assert.Equal(TestData.PhysicalInterfaceIndex, routes[0].InterfaceIndex);

        Assert.Equal("0.0.0.0", routes[1].Destination.ToString());
        Assert.Equal(1, routes[1].PrefixLength);
        Assert.Equal("128.0.0.0", routes[2].Destination.ToString());
        Assert.Equal(1, routes[2].PrefixLength);

        Assert.All(
            routes.Skip(1),
            route =>
            {
                Assert.Equal(IPAddress.Any, route.NextHop);
                Assert.Equal(TestData.TunnelInterfaceLuid, route.InterfaceLuid);
                Assert.Equal(TestData.TunnelInterfaceIndex, route.InterfaceIndex);
            });
    }

    [Fact]
    public void UsesConfiguredMetrics()
    {
        var routes = RoutePlanner.Build(
            TestData.RouteConfiguration(tunnelMetric: 5, physicalMetric: 25));

        Assert.All(routes.Skip(1), route => Assert.Equal(5u, route.Metric));
        Assert.Equal(25u, routes[0].Metric);
    }

    [Fact]
    public void RejectsIPv6Endpoint()
    {
        var configuration = TestData.RouteConfiguration() with
        {
            ServerEndpointAddress = IPAddress.Parse("2001:db8::1")
        };

        Assert.Throws<ArgumentException>(() => RoutePlanner.Build(configuration));
    }

    [Fact]
    public void RejectsMissingTunnelLuid()
    {
        var configuration = TestData.RouteConfiguration() with
        {
            TunnelInterfaceLuid = 0
        };

        Assert.Throws<ArgumentException>(() => RoutePlanner.Build(configuration));
    }
}
