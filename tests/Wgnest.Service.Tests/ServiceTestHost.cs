using Microsoft.AspNetCore.Builder;
using Wgnest.Service;

namespace Wgnest.Service.Tests;

internal sealed class ServiceTestHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private ServiceTestHost(WebApplication app, string pipeName)
    {
        _app = app;
        PipeName = pipeName;
    }

    public string PipeName { get; }

    public static async Task<ServiceTestHost> StartAsync(string allowedClientDirectory)
    {
        var pipeName = $"Wgnest-Test-{Guid.NewGuid():N}";
        var app = WgnestServiceHost.Build(
        [
            $"--Wgnest:PipeName={pipeName}",
            $"--Wgnest:AllowedClientPaths:0={allowedClientDirectory}",
            "--Logging:LogLevel:Default=Warning"
        ]);

        await app.StartAsync();
        return new ServiceTestHost(app, pipeName);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
