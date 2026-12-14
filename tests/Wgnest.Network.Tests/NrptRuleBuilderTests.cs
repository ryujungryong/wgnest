using System.Net;
using Wgnest.Network.Dns;
using Xunit;

namespace Wgnest.Network.Tests;

public sealed class NrptRuleBuilderTests
{
    [Fact]
    public void BuildsCatchAllAndEndpointExemption()
    {
        var configuration = new DnsConfiguration(
            [IPAddress.Parse("10.8.0.1"), IPAddress.Parse("10.8.0.2")],
            "VPN.Example.Test.");

        var rules = NrptRuleBuilder.Build(configuration, "marker-1");

        Assert.Equal(2, rules.Count);
        Assert.Equal(".", rules[0].Namespace);
        Assert.False(rules[0].IsExemption);
        Assert.Equal(
            ["10.8.0.1", "10.8.0.2"],
            rules[0].NameServers.Select(server => server.ToString()));
        Assert.Contains("marker-1", rules[0].Comment);
        Assert.Contains("marker-1", rules[0].DisplayName);

        Assert.Equal("vpn.example.test", rules[1].Namespace);
        Assert.True(rules[1].IsExemption);
        Assert.Empty(rules[1].NameServers);
        Assert.Equal(rules[0].Comment, rules[1].Comment);
    }

    [Fact]
    public void DeduplicatesServersAndSkipsMissingEndpoint()
    {
        var configuration = new DnsConfiguration(
            [
                IPAddress.Parse("10.8.0.1"),
                IPAddress.Parse("10.8.0.1"),
                IPAddress.Parse("10.8.0.2")
            ]);

        var rules = NrptRuleBuilder.Build(configuration, "marker");

        Assert.Single(rules);
        Assert.Equal(2, rules[0].NameServers.Count);
    }

    [Fact]
    public void SkipsEndpointWhenItIsTheCatchAllOrAnIpAddress()
    {
        Assert.Single(
            NrptRuleBuilder.Build(
                new DnsConfiguration([IPAddress.Parse("10.8.0.1")], "."),
                "marker"));

        Assert.Single(
            NrptRuleBuilder.Build(
                new DnsConfiguration([IPAddress.Parse("10.8.0.1")], "203.0.113.10"),
                "marker"));
    }

    [Fact]
    public void UsesConfiguredNamespace()
    {
        var rules = NrptRuleBuilder.Build(
            new DnsConfiguration([IPAddress.Parse("10.8.0.1")], Namespace: "corp.example.test"),
            "marker");

        Assert.Single(rules);
        Assert.Equal("corp.example.test", rules[0].Namespace);
    }

    [Fact]
    public void RejectsEmptyServerList()
    {
        var configuration = new DnsConfiguration([]);

        Assert.Throws<ArgumentException>(
            () => NrptRuleBuilder.Build(configuration, "marker"));
    }
}
