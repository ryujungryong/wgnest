using System.Runtime.InteropServices;

namespace Wgnest.Tunnel.Native;

// ABI source: WireGuardNT api/wireguard.h (WireGuardAdapterState).
public enum WireGuardAdapterState
{
    Down = 0,
    Up = 1
}

// ABI source: WireGuardNT api/wireguard.h (WireGuardAdapterLogState).
public enum WireGuardAdapterLogState
{
    Off = 0,
    On = 1,
    OnWithPrefix = 2
}

// ABI source: WireGuardNT api/wireguard.h (WireGuardLoggerLevel).
public enum WireGuardLoggerLevel
{
    Info = 0,
    Warn = 1,
    Error = 2
}

// ABI source: WireGuardNT api/wireguard.h (WIREGUARD_INTERFACE_FLAG).
[Flags]
public enum WireGuardInterfaceFlags : uint
{
    None = 0,
    HasPublicKey = 1 << 0,
    HasPrivateKey = 1 << 1,
    HasListenPort = 1 << 2,
    ReplacePeers = 1 << 3
}

// ABI source: WireGuardNT api/wireguard.h (WIREGUARD_PEER_FLAG).
[Flags]
public enum WireGuardPeerFlags : uint
{
    None = 0,
    HasPublicKey = 1 << 0,
    HasPresharedKey = 1 << 1,
    HasPersistentKeepalive = 1 << 2,
    HasEndpoint = 1 << 3,
    ReplaceAllowedIPs = 1 << 5,
    Remove = 1 << 6,
    UpdateOnly = 1 << 7
}

// ABI source: WireGuardNT api/wireguard.h (WIREGUARD_ALLOWED_IP_FLAG).
[Flags]
public enum WireGuardAllowedIpFlags : uint
{
    None = 0,
    Remove = 1 << 0
}

// ABI source: WireGuardNT api/wireguard.h (WIREGUARD_ADAPTER_HANDLE).
[StructLayout(LayoutKind.Sequential)]
public readonly struct WireGuardAdapterHandle
{
    public WireGuardAdapterHandle(nint value)
    {
        Value = value;
    }

    public nint Value { get; }

    public bool IsNull => Value == 0;

    public override string ToString() => $"0x{Value:X}";
}

// ABI source: Wintun api/wintun.h (WINTUN_ADAPTER_HANDLE).
[StructLayout(LayoutKind.Sequential)]
public readonly struct WintunAdapterHandle
{
    public WintunAdapterHandle(nint value)
    {
        Value = value;
    }

    public nint Value { get; }

    public bool IsNull => Value == 0;

    public override string ToString() => $"0x{Value:X}";
}

// ABI source: Wintun api/wintun.h (WINTUN_SESSION_HANDLE).
[StructLayout(LayoutKind.Sequential)]
public readonly struct WintunSessionHandle
{
    public WintunSessionHandle(nint value)
    {
        Value = value;
    }

    public nint Value { get; }

    public bool IsNull => Value == 0;

    public override string ToString() => $"0x{Value:X}";
}

// ABI source: Winsock ws2ipdef.h IN_ADDR / IN6_ADDR union in WireGuardAllowedIp.
[StructLayout(LayoutKind.Explicit, Size = 16)]
public unsafe struct WireGuardAddress
{
    [FieldOffset(0)]
    public uint V4;

    [FieldOffset(0)]
    public fixed byte V6[16];
}

// ABI source: Winsock ws2ipdef.h IN6_ADDR.
[StructLayout(LayoutKind.Explicit, Size = 16)]
public unsafe struct In6Address
{
    [FieldOffset(0)]
    public fixed byte Bytes[16];
}

// ABI source: Winsock ws2ipdef.h SOCKADDR_INET (SOCKADDR_IN / SOCKADDR_IN6 union).
[StructLayout(LayoutKind.Explicit, Size = 28)]
public struct SockaddrInet
{
    [FieldOffset(0)]
    public ushort Family;

    [FieldOffset(2)]
    public ushort Port;

    [FieldOffset(4)]
    public uint V4Address;

    [FieldOffset(8)]
    public In6Address V6Address;

    [FieldOffset(24)]
    public uint ScopeId;
}

// ABI source: WireGuardNT api/wireguard.h ALIGNED(8) struct _WIREGUARD_ALLOWED_IP.
[StructLayout(LayoutKind.Sequential, Pack = 8, Size = 24)]
public struct WireGuardAllowedIp
{
    public WireGuardAddress Address;
    public ushort AddressFamily;
    public byte Cidr;
    public WireGuardAllowedIpFlags Flags;
}

// ABI source: WireGuardNT api/wireguard.h ALIGNED(8) struct _WIREGUARD_PEER.
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public unsafe struct WireGuardPeer
{
    public WireGuardPeerFlags Flags;
    public uint Reserved;
    public fixed byte PublicKey[WireGuardKeyCodec.KeyLength];
    public fixed byte PresharedKey[WireGuardKeyCodec.KeyLength];
    public ushort PersistentKeepalive;
    public SockaddrInet Endpoint;
    public ulong TxBytes;
    public ulong RxBytes;
    public ulong LastHandshake;
    public uint AllowedIPsCount;
}

// ABI source: WireGuardNT api/wireguard.h ALIGNED(8) struct _WIREGUARD_INTERFACE.
[StructLayout(LayoutKind.Sequential, Pack = 8, Size = 80)]
public unsafe struct WireGuardInterface
{
    public WireGuardInterfaceFlags Flags;
    public ushort ListenPort;
    public fixed byte PrivateKey[WireGuardKeyCodec.KeyLength];
    public fixed byte PublicKey[WireGuardKeyCodec.KeyLength];
    public uint PeersCount;
}

public static class WireGuardNativeAbi
{
    private static readonly object Gate = new();
    private static bool _verified;

    public static void Verify()
    {
        lock (Gate)
        {
            if (_verified)
            {
                return;
            }

            VerifySize<WireGuardAdapterHandle>(
                IntPtr.Size,
                "WIREGUARD_ADAPTER_HANDLE");
            VerifySize<WintunAdapterHandle>(
                IntPtr.Size,
                "WINTUN_ADAPTER_HANDLE");
            VerifySize<WintunSessionHandle>(
                IntPtr.Size,
                "WINTUN_SESSION_HANDLE");
            VerifySize<WireGuardAddress>(16, "IN_ADDR/IN6_ADDR union");
            VerifySize<SockaddrInet>(28, "SOCKADDR_INET");
            VerifySize<WireGuardAllowedIp>(24, "WIREGUARD_ALLOWED_IP");
            VerifySize<WireGuardPeer>(136, "WIREGUARD_PEER");
            VerifySize<WireGuardInterface>(80, "WIREGUARD_INTERFACE");

            VerifyOffset<WireGuardInterface>(
                4,
                nameof(WireGuardInterface.ListenPort));
            VerifyOffset<WireGuardInterface>(
                6,
                nameof(WireGuardInterface.PrivateKey));
            VerifyOffset<WireGuardInterface>(
                38,
                nameof(WireGuardInterface.PublicKey));
            VerifyOffset<WireGuardInterface>(
                72,
                nameof(WireGuardInterface.PeersCount));

            VerifyOffset<WireGuardPeer>(
                4,
                nameof(WireGuardPeer.Reserved));
            VerifyOffset<WireGuardPeer>(
                8,
                nameof(WireGuardPeer.PublicKey));
            VerifyOffset<WireGuardPeer>(
                40,
                nameof(WireGuardPeer.PresharedKey));
            VerifyOffset<WireGuardPeer>(
                72,
                nameof(WireGuardPeer.PersistentKeepalive));
            VerifyOffset<WireGuardPeer>(
                76,
                nameof(WireGuardPeer.Endpoint));
            VerifyOffset<WireGuardPeer>(
                104,
                nameof(WireGuardPeer.TxBytes));
            VerifyOffset<WireGuardPeer>(
                112,
                nameof(WireGuardPeer.RxBytes));
            VerifyOffset<WireGuardPeer>(
                120,
                nameof(WireGuardPeer.LastHandshake));
            VerifyOffset<WireGuardPeer>(
                128,
                nameof(WireGuardPeer.AllowedIPsCount));

            VerifyOffset<WireGuardAllowedIp>(
                16,
                nameof(WireGuardAllowedIp.AddressFamily));
            VerifyOffset<WireGuardAllowedIp>(
                18,
                nameof(WireGuardAllowedIp.Cidr));
            VerifyOffset<WireGuardAllowedIp>(
                20,
                nameof(WireGuardAllowedIp.Flags));

            _verified = true;
        }
    }

    private static void VerifySize<T>(int expected, string nativeName)
        where T : struct
    {
        var actual = Marshal.SizeOf<T>();
        if (actual != expected)
        {
            throw new TypeLoadException(
                $"{nativeName} layout mismatch: expected {expected} bytes, " +
                $"managed size is {actual} bytes.");
        }
    }

    private static void VerifyOffset<T>(int expected, string fieldName)
        where T : struct
    {
        var actual = Marshal.OffsetOf<T>(fieldName).ToInt32();
        if (actual != expected)
        {
            throw new TypeLoadException(
                $"{typeof(T).Name}.{fieldName} layout mismatch: " +
                $"expected offset {expected}, managed offset is {actual}.");
        }
    }
}
