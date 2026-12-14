using System.Buffers.Binary;
using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Wgnest.Tunnel;

namespace Wgnest.Service;

public sealed partial class NetworkContextResolver : INetworkContextResolver
{
    private const ushort AddressFamilyInterNetwork = 2;

    static NetworkContextResolver()
    {
        AssertSize<SockaddrInet>(28, "SOCKADDR_INET");
        AssertSize<MibIpForwardRow2>(104, "MIB_IPFORWARD_ROW2");

        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.InterfaceLuid), 0);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.InterfaceIndex), 8);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.DestinationPrefix), 12);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.NextHop), 44);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.AddressFamily), 72);
    }

    public async Task<NetworkContext> ResolveAsync(
        string serverEndpoint,
        ulong tunnelInterfaceLuid,
        uint tunnelInterfaceIndex,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serverEndpoint);

        var endpoint = WireGuardEndpointParser.Parse(serverEndpoint);
        var (endpointAddress, hostName) =
            await ResolveEndpointAsync(endpoint.Host, cancellationToken)
                .ConfigureAwait(false);

        var row = GetBestRoute(endpointAddress);
        if (row.InterfaceLuid == 0 || row.InterfaceIndex == 0)
        {
            throw new InvalidOperationException(
                $"GetBestRoute2 returned no usable interface for endpoint " +
                $"'{endpointAddress}'.");
        }

        if (row.InterfaceLuid == tunnelInterfaceLuid ||
            row.InterfaceIndex == tunnelInterfaceIndex)
        {
            throw new InvalidOperationException(
                $"The route to endpoint '{endpointAddress}' already points at the " +
                "tunnel adapter. Reclaim the stale tunnel routes before connecting.");
        }

        // GetBestRoute2 leaves MIB_IPFORWARD_ROW2.AddressFamily at zero; the
        // address family is carried by the SOCKADDR_INET members instead.
        if (row.NextHop.Family != AddressFamilyInterNetwork)
        {
            throw new InvalidOperationException(
                $"The physical next hop for endpoint '{endpointAddress}' is not IPv4.");
        }

        return new NetworkContext(
            endpointAddress,
            row.NextHop.ToIpv4(),
            row.InterfaceLuid,
            row.InterfaceIndex,
            hostName);
    }

    private static async Task<(IPAddress Address, string? HostName)>
        ResolveEndpointAsync(string host, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(host, out var literal))
        {
            if (literal.AddressFamily != AddressFamily.InterNetwork)
            {
                throw new InvalidOperationException(
                    $"Server endpoint '{host}' must be an IPv4 address or an " +
                    "IPv4-resolvable hostname.");
            }

            return (literal, null);
        }

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(host, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (SocketException exception)
        {
            throw new InvalidOperationException(
                $"Cannot resolve server endpoint hostname '{host}': " +
                exception.Message,
                exception);
        }

        var address = addresses.FirstOrDefault(
            candidate => candidate.AddressFamily == AddressFamily.InterNetwork);
        if (address is null)
        {
            throw new InvalidOperationException(
                $"Server endpoint hostname '{host}' did not resolve to an IPv4 address.");
        }

        return (address, host);
    }

    private static MibIpForwardRow2 GetBestRoute(IPAddress destination)
    {
        var destinationSockaddr = SockaddrInet.FromIpv4(destination);
        var row = default(MibIpForwardRow2);

        // bestSourceAddress must be a real buffer, not NULL: passing NULL
        // makes GetBestRoute2 fail with ERROR_INVALID_PARAMETER (87).
        var bestSourceSockaddr = default(SockaddrInet);

        var result = IpHelperNative.GetBestRoute2(
            interfaceLuid: 0,
            interfaceIndex: 0,
            sourceAddress: 0,
            ref destinationSockaddr,
            addressSortOptions: 0,
            ref row,
            ref bestSourceSockaddr);

        if (result != 0)
        {
            throw new Win32Exception(
                unchecked((int)result),
                $"GetBestRoute2 failed for endpoint {destination}.");
        }

        return row;
    }

    private static void AssertSize<T>(int expected, string name)
        where T : struct
    {
        var actual = Marshal.SizeOf<T>();
        if (actual != expected)
        {
            throw new TypeLoadException(
                $"{name} layout mismatch: expected {expected} bytes, got {actual} bytes.");
        }
    }

    private static void AssertOffset<T>(string fieldName, int expected)
        where T : struct
    {
        var actual = Marshal.OffsetOf(typeof(T), fieldName).ToInt64();
        if (actual != expected)
        {
            throw new TypeLoadException(
                $"{typeof(T).Name}.{fieldName} offset mismatch: " +
                $"expected {expected} bytes, got {actual} bytes.");
        }
    }

    // SOCKADDR_INET is a 28-byte union. Four UInt32 fields represent the
    // 16-byte IPv6 address at offset 8 without raising the alignment to 8.
    [StructLayout(LayoutKind.Sequential)]
    private struct SockaddrInet
    {
        public ushort Family;
        public ushort Port;
        public uint AddressOrFlowInfo;
        public uint AddressWord0;
        public uint AddressWord1;
        public uint AddressWord2;
        public uint AddressWord3;
        public uint ScopeId;

        public static SockaddrInet FromIpv4(IPAddress address)
        {
            if (address.AddressFamily != AddressFamily.InterNetwork)
            {
                throw new ArgumentException(
                    "Only IPv4 addresses are supported.",
                    nameof(address));
            }

            var bytes = address.GetAddressBytes();
            return new SockaddrInet
            {
                Family = AddressFamilyInterNetwork,
                Port = 0,
                AddressOrFlowInfo = BinaryPrimitives.ReadUInt32LittleEndian(bytes)
            };
        }

        public readonly IPAddress ToIpv4()
        {
            if (Family != AddressFamilyInterNetwork)
            {
                throw new InvalidDataException(
                    $"SOCKADDR_INET family {Family} is not IPv4.");
            }

            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, AddressOrFlowInfo);
            return new IPAddress(bytes);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IpAddressPrefix
    {
        public SockaddrInet Prefix;
        public byte PrefixLength;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MibIpForwardRow2
    {
        public ulong InterfaceLuid;
        public uint InterfaceIndex;
        public IpAddressPrefix DestinationPrefix;
        public SockaddrInet NextHop;
        public ushort AddressFamily;
        public byte SitePrefixLength;
        public uint ValidLifetime;
        public uint PreferredLifetime;
        public uint Metric;
        public uint Protocol;
        public byte Loopback;
        public byte AutoconfigureAddress;
        public byte Publish;
        public byte Immortal;
        public uint Age;
        public uint Origin;
    }

    private static partial class IpHelperNative
    {
        [LibraryImport("iphlpapi.dll", SetLastError = true)]
        internal static partial uint GetBestRoute2(
            nint interfaceLuid,
            uint interfaceIndex,
            nint sourceAddress,
            ref SockaddrInet destinationAddress,
            uint addressSortOptions,
            ref MibIpForwardRow2 bestRoute,
            ref SockaddrInet bestSourceAddress);
    }
}
