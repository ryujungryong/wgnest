using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Wgnest.Tunnel.Native;

public sealed class WireGuardNativeApi : IWireGuardNativeApi
{
    private static readonly object LoggerGate = new();
    private static readonly WireGuardApi.WireGuardLoggerCallback Logger =
        Log;
    private static bool _loggerInstalled;

    public void EnsureNativeDependencies()
    {
        NativeDependencyPaths.ThrowIfMissing(
            NativeDependencyPaths.WireGuardFileName,
            NativeDependencyPaths.WintunFileName);
        WireGuardNativeAbi.Verify();
        EnsureLoggerInstalled();
    }

    public WireGuardAdapterHandle CreateAdapter(
        string name,
        Guid? requestedGuid)
        => WireGuardApi.CreateAdapter(name, TunnelConfiguration.DefaultAdapterName,
            requestedGuid);

    public WireGuardAdapterHandle OpenAdapter(string name)
        => WireGuardApi.OpenAdapter(name);

    public void CloseAdapter(WireGuardAdapterHandle adapter)
        => WireGuardApi.CloseAdapter(adapter);

    public void SetConfiguration(
        WireGuardAdapterHandle adapter,
        WireGuardNativeConfiguration configuration)
        => WireGuardApi.SetConfiguration(adapter, configuration);

    public void SetAdapterState(
        WireGuardAdapterHandle adapter,
        WireGuardAdapterState state)
        => WireGuardApi.SetAdapterState(adapter, state);

    public WireGuardAdapterState GetAdapterState(
        WireGuardAdapterHandle adapter)
        => WireGuardApi.GetAdapterState(adapter);

    public void SetAdapterLogging(
        WireGuardAdapterHandle adapter,
        WireGuardAdapterLogState logState)
        => WireGuardApi.SetAdapterLogging(adapter, logState);

    private static void EnsureLoggerInstalled()
    {
        lock (LoggerGate)
        {
            if (_loggerInstalled)
            {
                return;
            }

            WireGuardApi.WireGuardSetLogger(Logger);
            _loggerInstalled = true;
        }
    }

    private static void Log(
        WireGuardLoggerLevel level,
        ulong timestamp,
        nint message)
    {
        var text = Marshal.PtrToStringUni(message) ?? "";
        Trace.WriteLine($"[WireGuardNT {level}] {text}");
    }
}
