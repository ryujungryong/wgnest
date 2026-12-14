using System.Net;

namespace Wgnest.Service;

public sealed record NetworkContext(
    IPAddress ServerEndpointAddress,
    IPAddress PhysicalNextHop,
    ulong PhysicalInterfaceLuid,
    uint PhysicalInterfaceIndex,
    string? EndpointHostName);

public interface INetworkContextResolver
{
    Task<NetworkContext> ResolveAsync(
        string serverEndpoint,
        ulong tunnelInterfaceLuid,
        uint tunnelInterfaceIndex,
        CancellationToken cancellationToken = default);
}
