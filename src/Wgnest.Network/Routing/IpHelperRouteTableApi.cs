using System.Buffers.Binary;
using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;

namespace Wgnest.Network.Routing;

/// <summary>
/// IP Helper route table adapter. All route mutation goes through the
/// MIB_IPFORWARD_ROW2 APIs in iphlpapi.dll.
/// </summary>
internal sealed partial class IpHelperRouteTableApi : IRouteTableApi
{
    public const uint ErrorAccessDenied = 5;
    public const uint ErrorNotFound = 1168;
    public const uint ErrorObjectAlreadyExists = 5010;

    private const ushort AddressFamilyInterNetwork = 2;
    private const uint MibIpprotoNetmgmt = 3;
    private const uint NlRouteOriginManual = 0;
    private const uint InfiniteLifetime = 0xFFFFFFFF;

    static IpHelperRouteTableApi()
    {
        AssertSize<SockaddrInet>(28, "SOCKADDR_INET");
        AssertSize<IpAddressPrefix>(32, "IP_ADDRESS_PREFIX");
        AssertSize<MibIpForwardRow2>(104, "MIB_IPFORWARD_ROW2");

        AssertOffset<SockaddrInet>(nameof(SockaddrInet.Family), 0);
        AssertOffset<SockaddrInet>(nameof(SockaddrInet.AddressOrFlowInfo), 4);
        AssertOffset<IpAddressPrefix>(nameof(IpAddressPrefix.Prefix), 0);
        AssertOffset<IpAddressPrefix>(nameof(IpAddressPrefix.PrefixLength), 28);

        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.InterfaceLuid), 0);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.InterfaceIndex), 8);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.DestinationPrefix), 12);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.NextHop), 44);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.AddressFamily), 72);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.SitePrefixLength), 74);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.ValidLifetime), 76);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.PreferredLifetime), 80);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.Metric), 84);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.Protocol), 88);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.Loopback), 92);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.AutoconfigureAddress), 93);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.Publish), 94);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.Immortal), 95);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.Age), 96);
        AssertOffset<MibIpForwardRow2>(nameof(MibIpForwardRow2.Origin), 100);
    }

    public bool TryGet(RouteEntry entry, out RouteEntry? liveEntry)
    {
        var row = ToRow(entry);
        var result = IpHelperNative.GetIpForwardEntry2(ref row);

        if (result == ErrorNotFound)
        {
            liveEntry = null;
            return false;
        }

        if (result != 0)
        {
            throw new Win32Exception(
                unchecked((int)result),
                $"GetIpForwardEntry2 failed for {entry.Destination}/{entry.PrefixLength} " +
                $"(LUID {entry.InterfaceLuid}).");
        }

        liveEntry = FromRow(row);
        return true;
    }

    public uint Create(RouteEntry entry)
    {
        var row = ToRow(entry);
        return IpHelperNative.CreateIpForwardEntry2(ref row);
    }

    public uint Delete(RouteEntry entry)
    {
        var row = ToRow(entry);
        return IpHelperNative.DeleteIpForwardEntry2(ref row);
    }

    private static MibIpForwardRow2 ToRow(RouteEntry entry)
    {
        entry.Validate();

        var row = default(MibIpForwardRow2);
        IpHelperNative.InitializeIpForwardEntry(ref row);

        row.InterfaceLuid = entry.InterfaceLuid;
        row.InterfaceIndex = entry.InterfaceIndex;
        row.DestinationPrefix = new IpAddressPrefix
        {
            Prefix = SockaddrInet.FromIpv4(entry.Destination),
            PrefixLength = checked((byte)entry.PrefixLength)
        };
        row.NextHop = SockaddrInet.FromIpv4(entry.NextHop);
        row.AddressFamily = AddressFamilyInterNetwork;
        row.SitePrefixLength = 0;
        row.ValidLifetime = InfiniteLifetime;
        row.PreferredLifetime = InfiniteLifetime;
        row.Metric = entry.Metric;
        row.Protocol = MibIpprotoNetmgmt;
        row.Loopback = 0;
        row.AutoconfigureAddress = 0;
        row.Publish = 0;
        row.Immortal = 1;
        row.Age = 0;
        row.Origin = NlRouteOriginManual;

        return row;
    }

    private static RouteEntry FromRow(MibIpForwardRow2 row)
    {
        if (row.AddressFamily != AddressFamilyInterNetwork)
        {
            throw new InvalidDataException(
                $"GetIpForwardEntry2 returned address family {row.AddressFamily}; expected IPv4.");
        }

        return new RouteEntry(
            row.DestinationPrefix.Prefix.ToIpv4(),
            row.DestinationPrefix.PrefixLength,
            row.NextHop.ToIpv4(),
            row.InterfaceLuid,
            row.InterfaceIndex,
            row.Metric);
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
    internal struct SockaddrInet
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
            if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            {
                throw new ArgumentException("Only IPv4 addresses are supported.", nameof(address));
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
    internal struct IpAddressPrefix
    {
        public SockaddrInet Prefix;
        public byte PrefixLength;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MibIpForwardRow2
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
        [LibraryImport("iphlpapi.dll")]
        internal static partial void InitializeIpForwardEntry(ref MibIpForwardRow2 row);

        [LibraryImport("iphlpapi.dll")]
        internal static partial uint GetIpForwardEntry2(ref MibIpForwardRow2 row);

        [LibraryImport("iphlpapi.dll")]
        internal static partial uint CreateIpForwardEntry2(ref MibIpForwardRow2 row);

        [LibraryImport("iphlpapi.dll")]
        internal static partial uint DeleteIpForwardEntry2(ref MibIpForwardRow2 row);
    }
}
