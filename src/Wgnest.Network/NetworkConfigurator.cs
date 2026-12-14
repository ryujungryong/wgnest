using Wgnest.Network.Dns;
using Wgnest.Network.Routing;

namespace Wgnest.Network;

/// <summary>
/// Applies the full-tunnel route set first and NRPT second. If either step
/// fails, everything started by this connect is rolled back before the error
/// is returned, so DNS never points at a server the route set cannot reach.
/// </summary>
public sealed class NetworkConfigurator
{
    private readonly IRouteManager _routes;
    private readonly IDnsManager _dns;

    public NetworkConfigurator()
        : this(new RouteManager(), new DnsManager())
    {
    }

    public NetworkConfigurator(IRouteManager routes, IDnsManager dns)
    {
        _routes = routes;
        _dns = dns;
    }

    public async Task ApplyAsync(
        NetworkConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        configuration.Validate();

        var routeStarted = false;
        var dnsStarted = false;

        try
        {
            routeStarted = true;
            await _routes.ApplyAsync(
                configuration.ToRouteConfiguration(),
                cancellationToken).ConfigureAwait(false);

            dnsStarted = true;
            await _dns.ApplyAsync(
                configuration.ToDnsConfiguration(),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception applyFailure)
        {
            var rollbackFailures = new List<Exception>();

            // Remove DNS before routes: a DNS server pointing through a route
            // that no longer exists is worse than a route with no NRPT.
            if (dnsStarted)
            {
                try
                {
                    await _dns.ReclaimAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception rollbackFailure)
                {
                    rollbackFailures.Add(rollbackFailure);
                }
            }

            if (routeStarted)
            {
                try
                {
                    await _routes.ReclaimAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception rollbackFailure)
                {
                    rollbackFailures.Add(rollbackFailure);
                }
            }

            if (rollbackFailures.Count == 0)
            {
                throw;
            }

            var failures = new List<Exception> { applyFailure };
            failures.AddRange(rollbackFailures);
            throw new AggregateException(
                "Network configuration failed and rollback also failed.",
                failures);
        }
    }

    /// <summary>
    /// Disconnect path. Both reclaims are attempted even if the first fails;
    /// NRPT is removed first so no query is sent to a disappearing tunnel DNS.
    /// </summary>
    public async Task ReclaimAsync(CancellationToken cancellationToken = default)
    {
        // Disconnect teardown must finish even if the caller is shutting down.
        _ = cancellationToken;
        var failures = new List<Exception>();

        try
        {
            await _dns.ReclaimAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            failures.Add(failure);
        }

        try
        {
            await _routes.ReclaimAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            failures.Add(failure);
        }

        if (failures.Count == 1)
        {
            throw failures[0];
        }

        if (failures.Count > 1)
        {
            throw new AggregateException("Network teardown failed.", failures);
        }
    }
}
