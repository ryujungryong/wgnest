using System.Runtime.InteropServices;
using Wgnest.Network.Routing;
using Xunit;

namespace Wgnest.Network.Tests;

public sealed class NativeInteropTests
{
    [Fact]
    public void MibIpForwardRow2MatchesTheWindowsAbi()
    {
        Assert.Equal(28, Marshal.SizeOf<IpHelperRouteTableApi.SockaddrInet>());
        Assert.Equal(0, OffsetOf<IpHelperRouteTableApi.SockaddrInet>(nameof(IpHelperRouteTableApi.SockaddrInet.Family)));
        Assert.Equal(2, OffsetOf<IpHelperRouteTableApi.SockaddrInet>(nameof(IpHelperRouteTableApi.SockaddrInet.Port)));
        Assert.Equal(4, OffsetOf<IpHelperRouteTableApi.SockaddrInet>(nameof(IpHelperRouteTableApi.SockaddrInet.AddressOrFlowInfo)));
        Assert.Equal(24, OffsetOf<IpHelperRouteTableApi.SockaddrInet>(nameof(IpHelperRouteTableApi.SockaddrInet.ScopeId)));

        Assert.Equal(32, Marshal.SizeOf<IpHelperRouteTableApi.IpAddressPrefix>());
        Assert.Equal(0, OffsetOf<IpHelperRouteTableApi.IpAddressPrefix>(nameof(IpHelperRouteTableApi.IpAddressPrefix.Prefix)));
        Assert.Equal(28, OffsetOf<IpHelperRouteTableApi.IpAddressPrefix>(nameof(IpHelperRouteTableApi.IpAddressPrefix.PrefixLength)));

        Assert.Equal(104, Marshal.SizeOf<IpHelperRouteTableApi.MibIpForwardRow2>());
        Assert.Equal(0, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.InterfaceLuid)));
        Assert.Equal(8, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.InterfaceIndex)));
        Assert.Equal(12, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.DestinationPrefix)));
        Assert.Equal(44, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.NextHop)));
        Assert.Equal(72, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.AddressFamily)));
        Assert.Equal(74, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.SitePrefixLength)));
        Assert.Equal(76, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.ValidLifetime)));
        Assert.Equal(80, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.PreferredLifetime)));
        Assert.Equal(84, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.Metric)));
        Assert.Equal(88, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.Protocol)));
        Assert.Equal(92, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.Loopback)));
        Assert.Equal(93, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.AutoconfigureAddress)));
        Assert.Equal(94, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.Publish)));
        Assert.Equal(95, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.Immortal)));
        Assert.Equal(96, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.Age)));
        Assert.Equal(100, OffsetOf<IpHelperRouteTableApi.MibIpForwardRow2>(nameof(IpHelperRouteTableApi.MibIpForwardRow2.Origin)));
    }

    private static int OffsetOf<T>(string fieldName)
        where T : struct
        => checked((int)Marshal.OffsetOf<T>(fieldName));

    [Fact]
    public void IphlpapiExportsTheRouteEntryPoints()
    {
        var library = NativeLibrary.Load("iphlpapi.dll");
        try
        {
            Assert.True(NativeLibrary.TryGetExport(library, "InitializeIpForwardEntry", out _));
            Assert.True(NativeLibrary.TryGetExport(library, "GetIpForwardEntry2", out _));
            Assert.True(NativeLibrary.TryGetExport(library, "CreateIpForwardEntry2", out _));
            Assert.True(NativeLibrary.TryGetExport(library, "DeleteIpForwardEntry2", out _));
        }
        finally
        {
            NativeLibrary.Free(library);
        }
    }

    [Fact(Skip = "Requires administrator privilege: route mutation needs elevation; non-elevated New-NetRoute returns access denied.")]
    public async Task RouteManagerAppliesAndReclaimsOnTheHost()
    {
        var manager = new RouteManager();
        await manager.ApplyAsync(TestData.RouteConfiguration());
        await manager.ReclaimAsync();
    }

    [Fact(Skip = "Requires administrator privilege: the DnsClient WMI provider denies NRPT list/add to non-elevated callers.")]
    public void WmiNrptApiCanListRulesOnTheHost()
    {
        var api = new Wgnest.Network.Dns.WmiNrptRuleApi();
        _ = api.ListRules();
    }
}
