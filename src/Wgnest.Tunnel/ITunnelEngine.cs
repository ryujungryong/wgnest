using Wgnest.Contracts;

namespace Wgnest.Tunnel;

public interface ITunnelEngine
{
    bool IsRunning { get; }

    ulong AdapterLuid { get; }

    uint AdapterIndex { get; }

    event Action<VpnState>? StateChanged;

    Task ConnectAsync(
        TunnelConfiguration configuration,
        CancellationToken cancellationToken = default);

    Task DisconnectAsync(CancellationToken cancellationToken = default);

    Task<VpnState> GetStateAsync(CancellationToken cancellationToken = default);
}
