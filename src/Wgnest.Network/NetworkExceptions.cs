using Wgnest.Network.Routing;

namespace Wgnest.Network;

/// <summary>
/// Raised when route or NRPT reclamation cannot remove every recorded object.
/// Callers must treat this as a loud teardown failure, not a warning to ignore.
/// </summary>
public sealed class RouteReclaimException : Exception
{
    public RouteReclaimException(
        string message,
        IReadOnlyList<RouteEntry> survivors,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Survivors = survivors;
    }

    public IReadOnlyList<RouteEntry> Survivors { get; }
}

public sealed class RouteInstallException : Exception
{
    public RouteInstallException(
        string message,
        IReadOnlyList<RouteEntry> survivors,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Survivors = survivors;
    }

    public IReadOnlyList<RouteEntry> Survivors { get; }
}

public sealed class NrptReclaimException : Exception
{
    public NrptReclaimException(
        string message,
        IReadOnlyList<string> survivors,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Survivors = survivors;
    }

    public IReadOnlyList<string> Survivors { get; }
}

public sealed class NrptConfigurationException : Exception
{
    public NrptConfigurationException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
