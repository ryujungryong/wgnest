using System.Net;
using Wgnest.Network.Routing;

namespace Wgnest.Network.Tests;

internal static class TestData
{
    public const ulong TunnelInterfaceLuid = 0x0000_0001_0000_0002;
    public const ulong PhysicalInterfaceLuid = 0x0000_0003_0000_0004;
    public const uint TunnelInterfaceIndex = 12;
    public const uint PhysicalInterfaceIndex = 7;

    public static RouteConfiguration RouteConfiguration(
        uint tunnelMetric = 0,
        uint physicalMetric = 0)
        => new(
            TunnelInterfaceLuid,
            TunnelInterfaceIndex,
            PhysicalInterfaceLuid,
            PhysicalInterfaceIndex,
            IPAddress.Parse("203.0.113.10"),
            IPAddress.Parse("192.168.1.1"),
            tunnelMetric,
            physicalMetric);

    public static NetworkConfiguration NetworkConfiguration()
        => new(
            TunnelInterfaceLuid,
            TunnelInterfaceIndex,
            PhysicalInterfaceLuid,
            PhysicalInterfaceIndex,
            IPAddress.Parse("203.0.113.10"),
            IPAddress.Parse("192.168.1.1"),
            [IPAddress.Parse("10.8.0.1")],
            "vpn.example.test");

    public static RouteEntry Entry(
        string destination = "0.0.0.0",
        int prefixLength = 1,
        string nextHop = "0.0.0.0",
        ulong interfaceLuid = TunnelInterfaceLuid,
        uint interfaceIndex = TunnelInterfaceIndex,
        uint metric = 0)
        => new(
            IPAddress.Parse(destination),
            prefixLength,
            IPAddress.Parse(nextHop),
            interfaceLuid,
            interfaceIndex,
            metric);
}
