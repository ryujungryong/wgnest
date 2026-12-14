using System.Diagnostics;

namespace Wgnest.Network;

internal static class NetworkLog
{
    public static event Action<string>? WarningWritten;

    public static void Warning(string message)
    {
        Trace.TraceWarning(message);
        WarningWritten?.Invoke(message);
    }
}
