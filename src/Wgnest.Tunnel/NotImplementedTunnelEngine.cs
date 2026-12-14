using Wgnest.Contracts;

namespace Wgnest.Tunnel;

public sealed class NotImplementedTunnelEngine : ITunnelEngine
{
    public bool IsRunning => false;

    public ulong AdapterLuid => 0;

    public uint AdapterIndex => 0;

    public event Action<VpnState>? StateChanged;

    public Task ConnectAsync(
        TunnelConfiguration configuration,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException(
            "Use WireGuardTunnelEngine instead of NotImplementedTunnelEngine.");

    public Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        StateChanged?.Invoke(CreateState());
        return Task.CompletedTask;
    }

    public Task<VpnState> GetStateAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(CreateState());

    private static VpnState CreateState()
        => new()
        {
            Status = VpnConnectionStatus.Disconnected,
            TimestampUtc = DateTime.UtcNow,
            Message = "The WireGuard tunnel engine is not in use."
        };
}
