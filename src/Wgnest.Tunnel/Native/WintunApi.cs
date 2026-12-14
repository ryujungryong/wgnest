using System.Runtime.InteropServices;

namespace Wgnest.Tunnel.Native;

public static partial class WintunApi
{
    private const string LibraryName = NativeDependencyPaths.WintunFileName;

    public const uint MinRingCapacity = 0x20000;
    public const uint MaxRingCapacity = 0x4000000;
    public const uint MaxIpPacketSize = 0xFFFF;

    static WintunApi()
    {
        NativeLibraryResolver.EnsureRegistered();
    }

    [LibraryImport(
        LibraryName,
        EntryPoint = "WintunCreateAdapter",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16)]
    public static unsafe partial nint WintunCreateAdapter(
        string name,
        string tunnelType,
        Guid* requestedGuid);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WintunOpenAdapter",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint WintunOpenAdapter(string name);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WintunCloseAdapter",
        SetLastError = true)]
    public static partial void WintunCloseAdapter(nint adapter);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WintunStartSession",
        SetLastError = true)]
    public static partial nint WintunStartSession(nint adapter, uint capacity);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WintunEndSession",
        SetLastError = true)]
    public static partial void WintunEndSession(nint session);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WintunReceivePacket",
        SetLastError = true)]
    public static partial nint WintunReceivePacket(
        nint session,
        out uint packetSize);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WintunReleaseReceivePacket",
        SetLastError = true)]
    public static partial void WintunReleaseReceivePacket(
        nint session,
        nint packet);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WintunAllocateSendPacket",
        SetLastError = true)]
    public static partial nint WintunAllocateSendPacket(
        nint session,
        uint packetSize);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WintunSendPacket",
        SetLastError = true)]
    public static partial void WintunSendPacket(nint session, nint packet);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WintunGetAdapterLUID",
        SetLastError = true)]
    public static partial void WintunGetAdapterLuid(
        nint adapter,
        out ulong luid);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WintunGetRunningDriverVersion",
        SetLastError = true)]
    public static partial uint WintunGetRunningDriverVersion();

    public static unsafe WintunAdapterHandle CreateAdapter(
        string name,
        string tunnelType,
        Guid? requestedGuid = null)
    {
        var guid = requestedGuid ?? default;
        var handle = WintunCreateAdapter(
            name,
            tunnelType,
            requestedGuid.HasValue ? &guid : null);

        if (handle == 0)
        {
            throw NativeFailure(
                nameof(WintunCreateAdapter),
                LibraryName);
        }

        return new WintunAdapterHandle(handle);
    }

    public static WintunAdapterHandle OpenAdapter(string name)
    {
        var handle = WintunOpenAdapter(name);
        if (handle == 0)
        {
            throw NativeFailure(nameof(WintunOpenAdapter), LibraryName);
        }

        return new WintunAdapterHandle(handle);
    }

    public static WintunSessionHandle StartSession(
        WintunAdapterHandle adapter,
        uint capacity = MinRingCapacity)
    {
        var handle = WintunStartSession(adapter.Value, capacity);
        if (handle == 0)
        {
            throw NativeFailure(nameof(WintunStartSession), LibraryName);
        }

        return new WintunSessionHandle(handle);
    }

    public static nint ReceivePacket(
        WintunSessionHandle session,
        out uint packetSize)
    {
        var packet = WintunReceivePacket(session.Value, out packetSize);
        if (packet == 0)
        {
            throw NativeFailure(nameof(WintunReceivePacket), LibraryName);
        }

        return packet;
    }

    public static nint AllocateSendPacket(
        WintunSessionHandle session,
        uint packetSize)
    {
        var packet = WintunAllocateSendPacket(session.Value, packetSize);
        if (packet == 0)
        {
            throw NativeFailure(
                nameof(WintunAllocateSendPacket),
                LibraryName);
        }

        return packet;
    }

    public static uint GetRunningDriverVersion()
    {
        var version = WintunGetRunningDriverVersion();
        if (version == 0)
        {
            throw NativeFailure(
                nameof(WintunGetRunningDriverVersion),
                LibraryName);
        }

        return version;
    }

    public static ulong GetAdapterLuid(WintunAdapterHandle adapter)
    {
        WintunGetAdapterLuid(adapter.Value, out var luid);
        return luid;
    }

    public static void CloseAdapter(WintunAdapterHandle adapter)
        => WintunCloseAdapter(adapter.Value);

    public static void EndSession(WintunSessionHandle session)
        => WintunEndSession(session.Value);

    public static void ReleaseReceivePacket(
        WintunSessionHandle session,
        nint packet)
        => WintunReleaseReceivePacket(session.Value, packet);

    public static void SendPacket(WintunSessionHandle session, nint packet)
        => WintunSendPacket(session.Value, packet);

    private static NativeOperationException NativeFailure(
        string operation,
        string library)
        => new(operation, Marshal.GetLastPInvokeError(), library);
}
