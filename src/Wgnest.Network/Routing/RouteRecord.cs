namespace Wgnest.Network.Routing;

public enum RouteRecordState
{
    /// <summary>
    /// Written before creation. It proves only that an attempt was made;
    /// it never authorizes deletion.
    /// </summary>
    Pending = 0,

    /// <summary>
    /// Written only after CreateIpForwardEntry2 returned success.
    /// </summary>
    Created = 1
}

public sealed record RouteRecord(RouteEntry Entry, RouteRecordState State)
{
    public bool IsCreationConfirmed => State == RouteRecordState.Created;
}
