using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Transport.NamedPipes;
using ProtoBuf.Grpc.Server;
using Wgnest.Contracts;
using Wgnest.Contracts.Transport;
using Wgnest.Network;
using Wgnest.Service.Security;
using Wgnest.Tunnel;

namespace Wgnest.Service;

public static class WgnestServiceHost
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory
        });

        var pipeName = ResolvePipeName(builder.Configuration);
        var connectionRegistry = new NamedPipeConnectionRegistry();

        builder.Host.UseWindowsService(options =>
        {
            options.ServiceName = "Wgnest";
        });

        builder.Services.AddSingleton(connectionRegistry);
        builder.Services.AddSingleton<ClientProcessAuthorizer>();
        builder.Services.AddSingleton<ClientAuthorizationInterceptor>();

        // Kestrel creates the pipe instances itself. NamedPipeTransportOptions.PipeSecurity
        // is applied by Kestrel at NamedPipeServerStream creation time, so the ACL exists
        // before the first client can connect (no post-bind ACL race).
        builder.WebHost.UseNamedPipes(options =>
        {
            options.CurrentUserOnly = false;
            options.PipeSecurity = PipeSecurityFactory.Create();
        });

        builder.WebHost.ConfigureKestrel(options =>
        {
            options.ListenNamedPipe(
                pipeName,
                listenOptions =>
                {
                    listenOptions.Protocols = HttpProtocols.Http2;
                    listenOptions.Use(next => connection =>
                        TrackPipeConnectionAsync(connection, next, connectionRegistry));
                });
        });

        builder.Services.AddCodeFirstGrpc(options =>
        {
            options.Interceptors.Add<ClientAuthorizationInterceptor>();
        });
        builder.Services.AddSingleton<ITunnelEngine, WireGuardTunnelEngine>();
        builder.Services.AddSingleton(_ => new NetworkConfigurator());
        builder.Services.AddSingleton<ServiceProfileLoader>();
        builder.Services.AddSingleton<INetworkContextResolver, NetworkContextResolver>();
        builder.Services.AddSingleton<VpnSession>();
        builder.Services.AddSingleton<IVpnController, VpnController>();
        builder.Services.AddSingleton<IServiceController, ServiceController>();
        builder.Services.AddHostedService<ServiceLifecycleService>();

        var app = builder.Build();
        PipeHijackGuard.EnsureSafeToBind(pipeName, app.Logger);

        app.MapGrpcService<ServiceController>();
        app.MapGrpcService<VpnController>();

        return app;
    }

    private static string ResolvePipeName(IConfiguration configuration)
    {
        var configured = configuration["Wgnest:PipeName"];
        if (string.IsNullOrWhiteSpace(configured))
        {
            return PipeNameResolver.Resolve();
        }

        if (configured.IndexOfAny(['\\', '/', ':']) >= 0)
        {
            throw new InvalidDataException(
                "Wgnest:PipeName must be a bare pipe name without path separators.");
        }

        return configured;
    }

    private static async Task TrackPipeConnectionAsync(
        ConnectionContext connection,
        ConnectionDelegate next,
        NamedPipeConnectionRegistry registry)
    {
        var pipe = connection.Features.Get<IConnectionNamedPipeFeature>()?.NamedPipe;
        if (pipe is not null)
        {
            registry.Register(connection.ConnectionId, pipe);
        }

        try
        {
            await next(connection);
        }
        finally
        {
            registry.Unregister(connection.ConnectionId);
        }
    }
}
