using Grpc.Core;
using ProtoBuf.Grpc;
using Wgnest.Contracts;

namespace Wgnest.Service;

public sealed class ServiceController : IServiceController
{
    private readonly VpnSession _session;

    public ServiceController(VpnSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public Task<ServiceStatus> GetStatusAsync(CallContext context = default)
    {
        var version = typeof(ServiceController).Assembly.GetName().Version?.ToString()
            ?? "0.0.0";

        return Task.FromResult(new ServiceStatus
        {
            ServiceRunning = true,
            KillSwitchEnabled = false,
            Version = version,
            VpnState = _session.CurrentState
        });
    }

    public Task SetKillSwitchAsync(
        SetKillSwitchRequest request,
        CallContext context = default)
        => throw new RpcException(
            new Status(
                StatusCode.Unimplemented,
                "WFP kill switch filtering is not implemented."));
}
