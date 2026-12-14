namespace Wgnest.Network.Routing;

internal interface IRouteRecordStore
{
    IReadOnlyList<RouteRecord> Load();

    void Save(IReadOnlyList<RouteRecord> records);
}
