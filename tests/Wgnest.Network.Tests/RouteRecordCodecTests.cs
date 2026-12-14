using Wgnest.Network.Routing;
using Xunit;

namespace Wgnest.Network.Tests;

public sealed class RouteRecordCodecTests
{
    [Theory]
    [InlineData(RouteRecordState.Pending)]
    [InlineData(RouteRecordState.Created)]
    public void RoundTripsExactRecordedTupleAndState(RouteRecordState state)
    {
        var entry = TestData.Entry(
            destination: "128.0.0.0",
            prefixLength: 1,
            nextHop: "0.0.0.0",
            interfaceLuid: TestData.PhysicalInterfaceLuid,
            interfaceIndex: TestData.PhysicalInterfaceIndex,
            metric: 25);

        var line = RouteRecordCodec.Format(new RouteRecord(entry, state));

        Assert.True(RouteRecordCodec.TryParse(line, out var parsed));
        Assert.NotNull(parsed);
        Assert.Equal(state, parsed.State);
        Assert.Equal(entry, parsed.Entry);
        Assert.Equal("128.0.0.0", parsed.Entry.Destination.ToString());
        Assert.Equal("128.0.0.0", parsed.Entry.Mask.ToString());
        Assert.Equal(1, parsed.Entry.PrefixLength);
        Assert.Equal("0.0.0.0", parsed.Entry.NextHop.ToString());
        Assert.Equal(TestData.PhysicalInterfaceLuid, parsed.Entry.InterfaceLuid);
        Assert.Equal(25u, parsed.Entry.Metric);
    }

    [Theory]
    [InlineData(RouteRecordState.Pending, "v2|pending|0.0.0.0|128.0.0.0|1|0.0.0.0|4294967298|12|0")]
    [InlineData(RouteRecordState.Created, "v2|created|0.0.0.0|128.0.0.0|1|0.0.0.0|4294967298|12|0")]
    public void RecordsStateAndMaskSeparatelyFromDestination(
        RouteRecordState state,
        string expected)
    {
        var line = RouteRecordCodec.Format(new RouteRecord(TestData.Entry(), state));

        Assert.Equal(expected, line);
    }

    [Fact]
    public void LegacyRecordWithoutStateParsesAsPending()
    {
        const string legacy =
            "v1|0.0.0.0|128.0.0.0|1|0.0.0.0|4294967298|12|0";

        Assert.True(RouteRecordCodec.TryParse(legacy, out var parsed));
        Assert.NotNull(parsed);
        Assert.Equal(RouteRecordState.Pending, parsed.State);
        Assert.Equal(TestData.Entry(), parsed.Entry);
    }

    [Theory]
    [InlineData("")]
    [InlineData("v1|0.0.0.0|128.0.0.0|1|0.0.0.0|4294967298|12")]
    [InlineData("v2|0.0.0.0|128.0.0.0|1|0.0.0.0|4294967298|12|0")]
    [InlineData("v2|unknown|0.0.0.0|128.0.0.0|1|0.0.0.0|4294967298|12|0")]
    [InlineData("v1|0.0.0.0|255.255.255.255|1|0.0.0.0|4294967298|12|0")]
    [InlineData("v1|0.0.0.0|128.0.0.0|33|0.0.0.0|4294967298|12|0")]
    [InlineData("v1|::|ffff::|1|::|4294967298|12|0")]
    [InlineData("v2|pending|0.0.0.0|128.0.0.0|1|0.0.0.0|0|12|0")]
    public void RejectsMalformedOrInconsistentRecords(string value)
    {
        Assert.False(RouteRecordCodec.TryParse(value, out var parsed));
        Assert.Null(parsed);
    }
}
