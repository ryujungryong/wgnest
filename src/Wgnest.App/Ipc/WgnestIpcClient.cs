using System.IO.Pipes;
using Grpc.Net.Client;
using ProtoBuf.Grpc;
using ProtoBuf.Grpc.Client;
using Wgnest.Contracts;
using Wgnest.Contracts.Transport;

namespace Wgnest.App.Ipc;

public sealed class WgnestIpcClient : IWgnestIpcClient
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    private readonly GrpcChannel _channel;
    private readonly IVpnController _vpnController;
    private readonly IServiceController _serviceController;

    private WgnestIpcClient(GrpcChannel channel)
    {
        _channel = channel;
        _vpnController = channel.CreateGrpcService<IVpnController>();
        _serviceController = channel.CreateGrpcService<IServiceController>();
    }

    public static WgnestIpcClient Create()
    {
        var pipeName = PipeNameResolver.Resolve();

        var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (_, cancellationToken) =>
            {
                var pipe = new NamedPipeClientStream(
                    ".",
                    pipeName,
                    PipeDirection.InOut,
                    PipeOptions.Asynchronous);

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken);
                timeout.CancelAfter(ConnectTimeout);

                try
                {
                    await pipe.ConnectAsync(timeout.Token).ConfigureAwait(false);
                    return pipe;
                }
                catch (OperationCanceledException exception)
                    when (!cancellationToken.IsCancellationRequested)
                {
                    await pipe.DisposeAsync().ConfigureAwait(false);
                    throw new TimeoutException(
                        $"Timed out connecting to the Wgnest service pipe '{pipeName}'.",
                        exception);
                }
                catch
                {
                    await pipe.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            }
        };

        var channel = GrpcChannel.ForAddress(
            "http://localhost",
            new GrpcChannelOptions { HttpHandler = handler });

        return new WgnestIpcClient(channel);
    }

    public Task<ServiceStatus> GetStatusAsync(CallContext context = default)
        => _serviceController.GetStatusAsync(context);

    public Task SetKillSwitchAsync(
        SetKillSwitchRequest request,
        CallContext context = default)
        => _serviceController.SetKillSwitchAsync(request, context);

    public Task<ConnectReply> ConnectAsync(
        ConnectRequest request,
        CallContext context = default)
        => _vpnController.ConnectAsync(request, context);

    public Task DisconnectAsync(CallContext context = default)
        => _vpnController.DisconnectAsync(context);

    public async IAsyncEnumerable<VpnState> SubscribeStateAsync(
        CallContext context = default)
    {
        await foreach (var state in _vpnController
            .SubscribeStateAsync(context)
            .ConfigureAwait(false))
        {
            yield return state;
        }
    }

    public ValueTask DisposeAsync()
    {
        _channel.Dispose();
        return ValueTask.CompletedTask;
    }
}
