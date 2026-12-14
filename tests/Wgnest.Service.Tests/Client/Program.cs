using System.IO.Pipes;
using Grpc.Core;
using Grpc.Net.Client;
using ProtoBuf.Grpc.Client;
using Wgnest.Contracts;

var pipeName = ReadPipeName(args);
if (string.IsNullOrWhiteSpace(pipeName))
{
    Console.WriteLine("Missing required --pipe argument.");
    return 2;
}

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

    Console.WriteLine($"RpcStatusCode={StatusCode.OK}");
    Console.WriteLine($"ServiceRunning={status.ServiceRunning}");
    Console.WriteLine($"Version={status.Version}");
    return 0;
}
catch (RpcException exception)
{
    Console.WriteLine($"RpcStatusCode={exception.StatusCode}");
    Console.WriteLine($"RpcDetail={exception.Status.Detail}");
    return exception.StatusCode == StatusCode.Unauthenticated ? 10 : 1;
}
catch (Exception exception)
{
    Console.WriteLine($"ClientFailure={exception.GetType().Name}");
    Console.WriteLine(exception);
    return 1;
}

static string? ReadPipeName(string[] arguments)
{
    for (var index = 0; index < arguments.Length - 1; index++)
    {
        if (string.Equals(arguments[index], "--pipe", StringComparison.Ordinal))
        {
            return arguments[index + 1];
        }
    }

    return null;
}
