namespace Wgnest.Network.Routing;

internal interface IRouteTableApi
{
    bool TryGet(RouteEntry entry, out RouteEntry? liveEntry);

    uint Create(RouteEntry entry);

    uint Delete(RouteEntry entry);
}
