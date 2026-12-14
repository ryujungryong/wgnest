using Grpc.AspNetCore.Server;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Wgnest.Service.Security;

public sealed class ClientAuthorizationInterceptor : Interceptor
{
    private readonly ClientProcessAuthorizer _authorizer;
    private readonly NamedPipeConnectionRegistry _connectionRegistry;
    private readonly ILogger<ClientAuthorizationInterceptor> _logger;

    public ClientAuthorizationInterceptor(
        ClientProcessAuthorizer authorizer,
        NamedPipeConnectionRegistry connectionRegistry,
        ILogger<ClientAuthorizationInterceptor> logger)
    {
        _authorizer = authorizer;
        _connectionRegistry = connectionRegistry;
        _logger = logger;
    }

    public override Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request,
        ServerCallContext context,
        UnaryServerMethod<TRequest, TResponse> continuation)
    {
        Authorize(context);
        return continuation(request, context);
    }

    public override Task<TResponse> ClientStreamingServerHandler<TRequest, TResponse>(
        IAsyncStreamReader<TRequest> requestStream,
        ServerCallContext context,
        ClientStreamingServerMethod<TRequest, TResponse> continuation)
    {
        Authorize(context);
        return continuation(requestStream, context);
    }

    public override Task ServerStreamingServerHandler<TRequest, TResponse>(
        TRequest request,
        IServerStreamWriter<TResponse> responseStream,
        ServerCallContext context,
        ServerStreamingServerMethod<TRequest, TResponse> continuation)
    {
        Authorize(context);
        return continuation(request, responseStream, context);
    }

    public override Task DuplexStreamingServerHandler<TRequest, TResponse>(
        IAsyncStreamReader<TRequest> requestStream,
        IServerStreamWriter<TResponse> responseStream,
        ServerCallContext context,
        DuplexStreamingServerMethod<TRequest, TResponse> continuation)
    {
        Authorize(context);
        return continuation(requestStream, responseStream, context);
    }

    private void Authorize(ServerCallContext context)
    {
        HttpContext? httpContext;
        try
        {
            httpContext = context.GetHttpContext();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Unable to access the HTTP context for a gRPC call.");
            throw Unauthenticated("The client connection could not be identified.");
        }

        var pipe = httpContext.Features.Get<IConnectionNamedPipeFeature>()?.NamedPipe;
        if (pipe is null
            && !_connectionRegistry.TryGet(httpContext.Connection.Id, out pipe))
        {
            _logger.LogWarning(
                "No named-pipe handle was registered for connection {ConnectionId}.",
                httpContext.Connection.Id);
            throw Unauthenticated("The client named-pipe connection could not be resolved.");
        }

        var result = _authorizer.Authorize(pipe);
        if (!result.Allowed)
        {
            throw Unauthenticated(result.Reason);
        }

        _logger.LogDebug(
            "Authorized named-pipe client PID={ProcessId}; Path={ImagePath}.",
            result.ProcessId,
            result.ImagePath);
    }

    private static RpcException Unauthenticated(string detail)
        => new(new Status(StatusCode.Unauthenticated, detail));
}
