namespace Wgnest.Network;

public interface IDnsManager
{
    Task ApplyAsync(
        DnsConfiguration configuration,
        CancellationToken cancellationToken = default);

    Task ReclaimAsync(CancellationToken cancellationToken = default);
}
