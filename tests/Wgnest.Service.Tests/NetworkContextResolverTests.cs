using System.Net;
using Wgnest.Service;
using Xunit;

namespace Wgnest.Service.Tests;

/// <summary>
/// Exercises the real GetBestRoute2 interop. Resolving a route is read-only and
/// needs no elevation, so these run on any host with a default gateway.
/// </summary>
public sealed class NetworkContextResolverTests
{
    [Fact]
    public async Task ResolveReturnsAUsablePhysicalInterfaceForAPublicEndpoint()
    {
        var resolver = new NetworkContextResolver();

        var context = await resolver.ResolveAsync("1.1.1.1:51820", 0, 0);

        Assert.Equal(IPAddress.Parse("1.1.1.1"), context.ServerEndpointAddress);
        Assert.NotEqual(0UL, context.PhysicalInterfaceLuid);
        Assert.NotEqual(0u, context.PhysicalInterfaceIndex);
        Assert.Equal(
            System.Net.Sockets.AddressFamily.InterNetwork,
            context.PhysicalNextHop.AddressFamily);
        Assert.NotEqual(IPAddress.Any, context.PhysicalNextHop);
        Assert.Null(context.EndpointHostName);
    }

    [Fact]
    public async Task ResolveRejectsAnEndpointThatAlreadyRoutesIntoTheTunnel()
    {
        var resolver = new NetworkContextResolver();
        var physical = await resolver.ResolveAsync("1.1.1.1:51820", 0, 0);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => resolver.ResolveAsync(
                "1.1.1.1:51820",
                physical.PhysicalInterfaceLuid,
                physical.PhysicalInterfaceIndex));

        Assert.Contains("already points at the tunnel adapter", failure.Message);
    }

    [Fact]
    public async Task ResolveFailsForAnUnresolvableHostname()
    {
        var resolver = new NetworkContextResolver();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => resolver.ResolveAsync("not-a-real-host.invalid:51820", 0, 0));
    }
}
