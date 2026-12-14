using Microsoft.Win32;
using Wgnest.Network;
using Wgnest.Network.Dns;
using Wgnest.Network.Routing;

namespace Wgnest.Service;

/// <summary>
/// Reclaims recorded host state before Kestrel starts serving, and tears the
/// session down before the process exits.
/// </summary>
public sealed class ServiceLifecycleService : IHostedLifecycleService
{
    private readonly VpnSession _session;
    private readonly NetworkConfigurator _network;
    private readonly ILogger<ServiceLifecycleService> _logger;
    private int _stopped;

    public ServiceLifecycleService(
        VpnSession session,
        NetworkConfigurator network,
        ILogger<ServiceLifecycleService> logger)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(logger);
        _session = session;
        _network = network;
        _logger = logger;
    }

    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        if (!HasRecordedNetworkState())
        {
            _logger.LogInformation(
                "No recorded route or NRPT state from a previous process.");
            return;
        }

        try
        {
            await _network.ReclaimAsync(CancellationToken.None)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Reclaimed route and NRPT state left by a previous process.");
        }
        catch (Exception exception)
        {
            _logger.LogCritical(
                exception,
                "Startup reclamation failed; refusing to serve with stale host routes.");
            throw;
        }
    }

    public Task StartAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    public async Task StoppingAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }

        try
        {
            await _session.DisconnectAsync(CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logger.LogCritical(
                exception,
                "VPN session teardown failed while the service was stopping.");
        }

        if (!HasRecordedNetworkState())
        {
            return;
        }

        try
        {
            await _network.ReclaimAsync(CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logger.LogCritical(
                exception,
                "Network reclamation failed while the service was stopping.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    private static bool HasRecordedNetworkState()
    {
        using var routes = Registry.LocalMachine.OpenSubKey(
            RouteRegistryLayout.KeyPath,
            writable: false);
        using var nrpt = Registry.LocalMachine.OpenSubKey(
            NrptRegistryLayout.KeyPath,
            writable: false);
        return routes is not null || nrpt is not null;
    }
}
