namespace Wgnest.Network;

public interface IRouteManager
{
    Task ApplyAsync(
        RouteConfiguration configuration,
        CancellationToken cancellationToken = default);

    Task ReclaimAsync(CancellationToken cancellationToken = default);
}
