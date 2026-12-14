using Wgnest.Tunnel;
using Xunit;

namespace Wgnest.Tunnel.Tests;

public sealed class WireGuardConfigParserTests
{
    [Fact]
    public void ParsesRealisticClientConfig()
    {
        var configuration = WireGuardConfigParser.Parse(
            TestWireGuardConfig.RealisticClientConfig);

        Assert.Equal(TestWireGuardConfig.PrivateKey, configuration.PrivateKey);
        Assert.Equal(TestWireGuardConfig.PublicKey, configuration.ServerPublicKey);
        Assert.Equal(TestWireGuardConfig.PresharedKey, configuration.PresharedKey);
        Assert.Equal("10.8.0.2/32", configuration.AssignedAddress);
        Assert.Equal("1.1.1.1", configuration.DnsServer);
        Assert.Equal(["10.8.0.2/32"], configuration.Addresses);
        Assert.Equal(["1.1.1.1"], configuration.DnsServers);
        Assert.Equal(["0.0.0.0/0"], configuration.AllowedIPs);
        Assert.Equal("203.0.113.10:51820", configuration.ServerEndpoint);
        Assert.Equal((ushort)25, configuration.PersistentKeepalive);
        Assert.Equal(TunnelConfiguration.DefaultAdapterName, configuration.AdapterName);
    }

    [Fact]
    public void RejectsBase64KeyThatIsNot32Bytes()
    {
        var shortKey = Convert.ToBase64String(new byte[31]);
        var config = TestWireGuardConfig.ReplacePrivateKey(
            TestWireGuardConfig.RealisticClientConfig,
            shortKey);

        var exception = Assert.Throws<WireGuardConfigurationException>(
            () => WireGuardConfigParser.Parse(config));

        Assert.Equal("PrivateKey", exception.FieldName);
        Assert.Contains("exactly 32 bytes", exception.Message);
    }

    [Fact]
    public void RejectsInvalidCidrPrefix()
    {
        var config = TestWireGuardConfig.RealisticClientConfig.Replace(
            "AllowedIPs = 0.0.0.0/0",
            "AllowedIPs = 10.8.0.0/33");

        var exception = Assert.Throws<WireGuardConfigurationException>(
            () => WireGuardConfigParser.Parse(config));

        Assert.Equal("AllowedIPs", exception.FieldName);
        Assert.Contains("between 0 and 32", exception.Message);
    }

    [Fact]
    public void RejectsDuplicatePeerSections()
    {
        var config = TestWireGuardConfig.RealisticClientConfig + """

            [Peer]
            PublicKey = AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=
            AllowedIPs = 10.0.0.0/8
            Endpoint = 198.51.100.1:51820
            """;

        var exception = Assert.Throws<WireGuardConfigurationException>(
            () => WireGuardConfigParser.Parse(config));

        Assert.Contains("Duplicate [Peer]", exception.Message);
    }
}
