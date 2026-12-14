using System.ServiceModel;
using ProtoBuf.Grpc;

namespace Wgnest.Contracts;

[ServiceContract]
public interface IServiceController
{
    Task<ServiceStatus> GetStatusAsync(CallContext context = default);

    Task SetKillSwitchAsync(SetKillSwitchRequest request, CallContext context = default);
}
