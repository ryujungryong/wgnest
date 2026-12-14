using System.Buffers.Binary;
using Wgnest.Tunnel;
using Wgnest.Tunnel.Native;
using Xunit;

namespace Wgnest.Tunnel.Tests;

public sealed class WireGuardAllowedIpParserTests
{
    [Theory]
    [InlineData("10.8.0.0/24", WireGuardAllowedIpParser.AddressFamilyInet, 24, new byte[] { 10, 8, 0, 0 })]
    [InlineData("0.0.0.0/0", WireGuardAllowedIpParser.AddressFamilyInet, 0, new byte[] { 0, 0, 0, 0 })]
    [InlineData("198.51.100.7/32", WireGuardAllowedIpParser.AddressFamilyInet, 32, new byte[] { 198, 51, 100, 7 })]
    public void ParsesIpv4Cidr(
        string cidr,
        ushort expectedFamily,
        byte expectedPrefix,
        byte[] expectedAddress)
    {
        var parsed = WireGuardAllowedIpParser.Parse(cidr);

        Assert.Equal(expectedFamily, parsed.AddressFamily);
        Assert.Equal(expectedPrefix, parsed.Cidr);
        Assert.Equal(
            expectedAddress,
            WireGuardAllowedIpParser.GetAddressBytes(parsed));
    }

    [Fact]
    public void ParsesIpv6Cidr()
    {
        var parsed = WireGuardAllowedIpParser.Parse("fd00::/64");
        var address = WireGuardAllowedIpParser.GetAddressBytes(parsed);

        Assert.Equal(WireGuardAllowedIpParser.AddressFamilyInet6, parsed.AddressFamily);
        Assert.Equal((byte)64, parsed.Cidr);
        Assert.Equal(16, address.Length);
        Assert.Equal(0xfd, address[0]);
    }

    [Fact]
    public void TranslationUsesNativePeerFlagsAndEndpoint()
    {
        var configuration = WireGuardConfigParser.Parse(
            TestWireGuardConfig.RealisticClientConfig);

        var native = WireGuardNativeConfigurationTranslator.Translate(configuration);
        var peer = native.Peers[0];
        var endpointBytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(
            endpointBytes,
            peer.Endpoint.V4Address);

        Assert.Equal(WireGuardInterfaceFlags.HasPrivateKey |
                     WireGuardInterfaceFlags.ReplacePeers,
            native.Interface.Flags);
        Assert.Equal(1u, native.Interface.PeersCount);
        Assert.Equal(WireGuardPeerFlags.HasPublicKey |
                     WireGuardPeerFlags.HasPresharedKey |
                     WireGuardPeerFlags.HasPersistentKeepalive |
                     WireGuardPeerFlags.HasEndpoint |
                     WireGuardPeerFlags.ReplaceAllowedIPs,
            peer.Flags);
        Assert.Equal((ushort)25, peer.PersistentKeepalive);
        Assert.Equal(1u, peer.AllowedIPsCount);
        Assert.Equal(WireGuardAllowedIpParser.AddressFamilyInet, peer.Endpoint.Family);
        Assert.Equal(
            (ushort)51820,
            BinaryPrimitives.ReverseEndianness(peer.Endpoint.Port));
        Assert.Equal(new byte[] { 203, 0, 113, 10 }, endpointBytes);
        Assert.Single(native.AllowedIPs);
        Assert.Single(native.AllowedIPs[0]);
        Assert.Equal(
            80 + 136 + 24,
            WireGuardNativeConfigurationWriter.GetRequiredSize(native));
    }

    [Fact]
    public unsafe void TranslationPreservesIpv6EndpointScopeId()
    {
        var configuration = new TunnelConfiguration
        {
            PrivateKey = TestWireGuardConfig.PrivateKey,
            ServerPublicKey = TestWireGuardConfig.PublicKey,
            ServerEndpoint = "[fe80::1%12]:51820",
            Addresses = ["fd00::2/64"],
            AssignedAddress = "fd00::2/64",
            AllowedIPs = ["::/0"]
        };

        var native = WireGuardNativeConfigurationTranslator.Translate(
            configuration);
        var endpoint = native.Peers[0].Endpoint;

        Assert.Equal(WireGuardAllowedIpParser.AddressFamilyInet6, endpoint.Family);
        Assert.Equal(12u, endpoint.ScopeId);
        Assert.Equal(
            (ushort)51820,
            BinaryPrimitives.ReverseEndianness(endpoint.Port));
        Assert.Equal(0xfe, endpoint.V6Address.Bytes[0]);
        Assert.Equal(0x80, endpoint.V6Address.Bytes[1]);
    }

    [Fact]
    public unsafe void TranslationLeavesUnscopedIpv6EndpointScopeIdZero()
    {
        var configuration = new TunnelConfiguration
        {
            PrivateKey = TestWireGuardConfig.PrivateKey,
            ServerPublicKey = TestWireGuardConfig.PublicKey,
            ServerEndpoint = "[::1]:51820",
            Addresses = ["fd00::2/64"],
            AssignedAddress = "fd00::2/64",
            AllowedIPs = ["::/0"]
        };

        var native = WireGuardNativeConfigurationTranslator.Translate(
            configuration);
        var endpoint = native.Peers[0].Endpoint;

        Assert.Equal(WireGuardAllowedIpParser.AddressFamilyInet6, endpoint.Family);
        Assert.Equal(0u, endpoint.ScopeId);
        Assert.Equal(
            (ushort)51820,
            BinaryPrimitives.ReverseEndianness(endpoint.Port));
        for (var index = 0; index < 15; index++)
        {
            Assert.Equal(0, endpoint.V6Address.Bytes[index]);
        }

        Assert.Equal(1, endpoint.V6Address.Bytes[15]);
    }
}
