using System.IO.Pipes;
using Grpc.Net.Client;
using ProtoBuf.Grpc.Client;
using Wgnest.Contracts;
using Wgnest.Contracts.Transport;
using Wgnest.Service;

var pipeName = PipeNameResolver.Resolve();
await using var app = WgnestServiceHost.Build(args);

await app.StartAsync();
try
{
    using var handler = new SocketsHttpHandler
    {
        ConnectCallback = async (_, cancellationToken) =>
        {
            var pipe = new NamedPipeClientStream(
                ".",
                pipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous);

            await pipe.ConnectAsync(cancellationToken);
            return pipe;
        }
    };

    using var channel = GrpcChannel.ForAddress(
        "http://localhost",
        new GrpcChannelOptions { HttpHandler = handler });

    var client = channel.CreateGrpcService<IServiceController>();
    var status = await client.GetStatusAsync();

    Console.WriteLine($"Pipe: {PipeNameResolver.ResolvePath()}");
    Console.WriteLine(
        $"Status: ServiceRunning={status.ServiceRunning}; " +
        $"KillSwitchEnabled={status.KillSwitchEnabled}; " +
        $"Version={status.Version}; " +
        $"VpnState={status.VpnState.Status}");

    return string.IsNullOrWhiteSpace(status.Version) ? 1 : 0;
}
finally
{
    await app.StopAsync();
}
