using Wgnest.Network.Routing;
using Xunit;

namespace Wgnest.Network.Tests;

public sealed class RouteEntryMatcherTests
{
    [Fact]
    public void MatchesWhenEveryTupleFieldIsEqual()
    {
        var recorded = TestData.Entry(metric: 10);
        var live = TestData.Entry(metric: 10);

        Assert.True(RouteEntryMatcher.Matches(recorded, live));
    }

    [Fact]
    public void InterfaceIndexChangeDoesNotBreakOwnership()
    {
        var recorded = TestData.Entry(interfaceIndex: 12);
        var live = TestData.Entry(interfaceIndex: 99);

        Assert.True(RouteEntryMatcher.Matches(recorded, live));
    }

    [Theory]
    [InlineData("1.0.0.0", 1, "0.0.0.0", TestData.TunnelInterfaceLuid, 0u)]
    [InlineData("0.0.0.0", 2, "0.0.0.0", TestData.TunnelInterfaceLuid, 0u)]
    [InlineData("0.0.0.0", 1, "192.168.1.1", TestData.TunnelInterfaceLuid, 0u)]
    [InlineData("0.0.0.0", 1, "0.0.0.0", TestData.PhysicalInterfaceLuid, 0u)]
    [InlineData("0.0.0.0", 1, "0.0.0.0", TestData.TunnelInterfaceLuid, 1u)]
    public void AnyTupleDifferenceMeansNotOurs(
        string destination,
        int prefixLength,
        string nextHop,
        ulong interfaceLuid,
        uint metric)
    {
        var recorded = TestData.Entry();
        var live = TestData.Entry(
            destination,
            prefixLength,
            nextHop,
            interfaceLuid,
            TestData.TunnelInterfaceIndex,
            metric);

        Assert.False(RouteEntryMatcher.Matches(recorded, live));
    }
}
