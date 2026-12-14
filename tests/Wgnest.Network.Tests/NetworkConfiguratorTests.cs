using Xunit;

namespace Wgnest.Network.Tests;

public sealed class NetworkConfiguratorTests
{
    [Fact]
    public async Task AppliesRoutesBeforeDns()
    {
        var log = new List<string>();
        var configurator = new NetworkConfigurator(
            new RecordingRouteManager(log),
            new RecordingDnsManager(log));

        await configurator.ApplyAsync(TestData.NetworkConfiguration());

        Assert.Equal(["route.apply", "dns.apply"], log);
    }

    [Fact]
    public async Task DnsFailureRollsBackRoutesAndDns()
    {
        var log = new List<string>();
        var configurator = new NetworkConfigurator(
            new RecordingRouteManager(log),
            new RecordingDnsManager(log)
            {
                ApplyFailure = new InvalidOperationException("NRPT unavailable")
            });

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => configurator.ApplyAsync(TestData.NetworkConfiguration()));

        Assert.Equal("NRPT unavailable", failure.Message);
        Assert.Equal(
            ["route.apply", "dns.apply", "dns.reclaim", "route.reclaim"],
            log);
    }

    [Fact]
    public async Task RouteFailureDoesNotApplyDns()
    {
        var log = new List<string>();
        var configurator = new NetworkConfigurator(
            new RecordingRouteManager(log)
            {
                ApplyFailure = new InvalidOperationException("route denied")
            },
            new RecordingDnsManager(log));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => configurator.ApplyAsync(TestData.NetworkConfiguration()));

        Assert.Equal(["route.apply", "route.reclaim"], log);
    }

    [Fact]
    public async Task RollbackFailureIsNotSwallowed()
    {
        var log = new List<string>();
        var configurator = new NetworkConfigurator(
            new RecordingRouteManager(log)
            {
                ReclaimFailure = new InvalidOperationException("route reclaim failed")
            },
            new RecordingDnsManager(log)
            {
                ApplyFailure = new InvalidOperationException("NRPT unavailable")
            });

        var failure = await Assert.ThrowsAsync<AggregateException>(
            () => configurator.ApplyAsync(TestData.NetworkConfiguration()));

        Assert.Contains(
            failure.InnerExceptions,
            error => error.Message == "NRPT unavailable");
        Assert.Contains(
            failure.InnerExceptions,
            error => error.Message == "route reclaim failed");
        Assert.Equal(
            ["route.apply", "dns.apply", "dns.reclaim", "route.reclaim"],
            log);
    }

    [Fact]
    public async Task ReclaimRemovesDnsBeforeRoutes()
    {
        var log = new List<string>();
        var configurator = new NetworkConfigurator(
            new RecordingRouteManager(log),
            new RecordingDnsManager(log));

        await configurator.ReclaimAsync();

        Assert.Equal(["dns.reclaim", "route.reclaim"], log);
    }

    [Fact]
    public async Task ReclaimAttemptsBothSidesWhenDnsFails()
    {
        var log = new List<string>();
        var configurator = new NetworkConfigurator(
            new RecordingRouteManager(log),
            new RecordingDnsManager(log)
            {
                ReclaimFailure = new InvalidOperationException("NRPT reclaim failed")
            });

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => configurator.ReclaimAsync());

        Assert.Equal("NRPT reclaim failed", failure.Message);
        Assert.Equal(["dns.reclaim", "route.reclaim"], log);
    }

    private sealed class RecordingRouteManager : IRouteManager
    {
        private readonly List<string> _log;

        public RecordingRouteManager(List<string> log)
        {
            _log = log;
        }

        public Exception? ApplyFailure { get; init; }

        public Exception? ReclaimFailure { get; init; }

        public Task ApplyAsync(
            Wgnest.Network.RouteConfiguration configuration,
            CancellationToken cancellationToken = default)
        {
            _log.Add("route.apply");
            return ApplyFailure is null
                ? Task.CompletedTask
                : Task.FromException(ApplyFailure);
        }

        public Task ReclaimAsync(CancellationToken cancellationToken = default)
        {
            _log.Add("route.reclaim");
            return ReclaimFailure is null
                ? Task.CompletedTask
                : Task.FromException(ReclaimFailure);
        }
    }

    private sealed class RecordingDnsManager : IDnsManager
    {
        private readonly List<string> _log;

        public RecordingDnsManager(List<string> log)
        {
            _log = log;
        }

        public Exception? ApplyFailure { get; init; }

        public Exception? ReclaimFailure { get; init; }

        public Task ApplyAsync(
            Wgnest.Network.DnsConfiguration configuration,
            CancellationToken cancellationToken = default)
        {
            _log.Add("dns.apply");
            return ApplyFailure is null
                ? Task.CompletedTask
                : Task.FromException(ApplyFailure);
        }

        public Task ReclaimAsync(CancellationToken cancellationToken = default)
        {
            _log.Add("dns.reclaim");
            return ReclaimFailure is null
                ? Task.CompletedTask
                : Task.FromException(ReclaimFailure);
        }
    }
}
