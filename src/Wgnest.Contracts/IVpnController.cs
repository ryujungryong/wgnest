using System.ServiceModel;
using ProtoBuf.Grpc;

namespace Wgnest.Contracts;

// protobuf-net maps DataMember.Order to protobuf field numbers. Keep every
// Order positive, contiguous, and append-only; never renumber a shipped member.
[ServiceContract]
public interface IVpnController
{
    Task<ConnectReply> ConnectAsync(ConnectRequest request, CallContext context = default);

    Task DisconnectAsync(CallContext context = default);

    IAsyncEnumerable<VpnState> SubscribeStateAsync(CallContext context = default);
}
