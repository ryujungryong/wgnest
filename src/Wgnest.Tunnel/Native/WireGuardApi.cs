using System.Runtime.InteropServices;

namespace Wgnest.Tunnel.Native;

public static partial class WireGuardApi
{
    private const string LibraryName = NativeDependencyPaths.WireGuardFileName;
    private const int ErrorMoreData = 234;

    static WireGuardApi()
    {
        NativeLibraryResolver.EnsureRegistered();
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    public delegate void WireGuardLoggerCallback(
        WireGuardLoggerLevel level,
        ulong timestamp,
        nint message);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WireGuardCreateAdapter",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16)]
    public static unsafe partial nint WireGuardCreateAdapter(
        string name,
        string tunnelType,
        Guid* requestedGuid);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WireGuardOpenAdapter",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint WireGuardOpenAdapter(string name);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WireGuardCloseAdapter",
        SetLastError = true)]
    public static partial void WireGuardCloseAdapter(nint adapter);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WireGuardSetConfiguration",
        SetLastError = true)]
    public static partial int WireGuardSetConfiguration(
        nint adapter,
        nint config,
        uint bytes);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WireGuardGetConfiguration",
        SetLastError = true)]
    public static partial int WireGuardGetConfiguration(
        nint adapter,
        nint config,
        ref uint bytes);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WireGuardSetAdapterState",
        SetLastError = true)]
    public static partial int WireGuardSetAdapterState(
        nint adapter,
        WireGuardAdapterState state);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WireGuardGetAdapterState",
        SetLastError = true)]
    public static partial int WireGuardGetAdapterState(
        nint adapter,
        out WireGuardAdapterState state);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WireGuardSetAdapterLogging",
        SetLastError = true)]
    public static partial int WireGuardSetAdapterLogging(
        nint adapter,
        WireGuardAdapterLogState logState);

    [LibraryImport(
        LibraryName,
        EntryPoint = "WireGuardSetLogger",
        SetLastError = true)]
    public static partial void WireGuardSetLogger(
        WireGuardLoggerCallback? newLogger);

    public static unsafe WireGuardAdapterHandle CreateAdapter(
        string name,
        string tunnelType,
        Guid? requestedGuid = null)
    {
        var guid = requestedGuid ?? default;
        var handle = WireGuardCreateAdapter(
            name,
            tunnelType,
            requestedGuid.HasValue ? &guid : null);

        if (handle == 0)
        {
            throw NativeFailure(nameof(WireGuardCreateAdapter));
        }

        return new WireGuardAdapterHandle(handle);
    }

    public static WireGuardAdapterHandle OpenAdapter(string name)
    {
        var handle = WireGuardOpenAdapter(name);
        if (handle == 0)
        {
            throw NativeFailure(nameof(WireGuardOpenAdapter));
        }

        return new WireGuardAdapterHandle(handle);
    }

    public static void CloseAdapter(WireGuardAdapterHandle adapter)
        => WireGuardCloseAdapter(adapter.Value);

    public static void SetConfiguration(
        WireGuardAdapterHandle adapter,
        WireGuardNativeConfiguration configuration)
    {
        var bytes = WireGuardNativeConfigurationWriter.Write(
            configuration,
            out var buffer);

        try
        {
            if (WireGuardSetConfiguration(
                    adapter.Value,
                    buffer,
                    (uint)bytes) == 0)
            {
                throw NativeFailure(nameof(WireGuardSetConfiguration));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public static byte[] GetConfiguration(WireGuardAdapterHandle adapter)
    {
        WireGuardNativeAbi.Verify();

        uint bytes = (uint)Marshal.SizeOf<WireGuardInterface>();
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var buffer = Marshal.AllocHGlobal((int)bytes);
            try
            {
                if (WireGuardGetConfiguration(
                        adapter.Value,
                        buffer,
                        ref bytes) != 0)
                {
                    var configuration = new byte[(int)bytes];
                    Marshal.Copy(buffer, configuration, 0, configuration.Length);
                    return configuration;
                }

                var error = Marshal.GetLastPInvokeError();
                if (error != ErrorMoreData)
                {
                    throw new NativeOperationException(
                        nameof(WireGuardGetConfiguration),
                        error,
                        LibraryName);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        throw new NativeOperationException(
            nameof(WireGuardGetConfiguration),
            ErrorMoreData,
            LibraryName);
    }

    public static void SetAdapterState(
        WireGuardAdapterHandle adapter,
        WireGuardAdapterState state)
    {
        if (WireGuardSetAdapterState(adapter.Value, state) == 0)
        {
            throw NativeFailure(nameof(WireGuardSetAdapterState));
        }
    }

    public static WireGuardAdapterState GetAdapterState(
        WireGuardAdapterHandle adapter)
    {
        if (WireGuardGetAdapterState(adapter.Value, out var state) == 0)
        {
            throw NativeFailure(nameof(WireGuardGetAdapterState));
        }

        return state;
    }

    public static void SetAdapterLogging(
        WireGuardAdapterHandle adapter,
        WireGuardAdapterLogState logState)
    {
        if (WireGuardSetAdapterLogging(adapter.Value, logState) == 0)
        {
            throw NativeFailure(nameof(WireGuardSetAdapterLogging));
        }
    }

    private static NativeOperationException NativeFailure(string operation)
        => new(operation, Marshal.GetLastPInvokeError(), LibraryName);
}
