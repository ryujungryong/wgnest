using System.Net;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Wgnest.Contracts;
using Wgnest.Network;
using Wgnest.Tunnel;
using Xunit;

namespace Wgnest.Service.Tests;

public sealed class VpnSessionTests
{
    [Fact]
    public void NetworkContextNativeLayoutMatchesWindowsAbi()
    {
        _ = new NetworkContextResolver();
    }

    [Fact]
    public async Task ConnectRunsTunnelResolveRoutesDnsThenConnected()
    {
        var log = new List<string>();
        var tunnel = new RecordingTunnelEngine(log);
        var routes = new RecordingRouteManager(log);
        var dns = new RecordingDnsManager(log);
        var resolver = new RecordingContextResolver(log);
        using var session = CreateSession(tunnel, routes, dns, resolver);
        session.StateChanged += state => log.Add($"state:{state.Status}");

        await session.ConnectAsync(Profile());

        Assert.Equal(
            [
                "state:Connecting",
                "tunnel.connect",
                "context.resolve",
                "route.apply",
                "dns.apply",
                "state:Connected"
            ],
            log);
        Assert.Equal(VpnConnectionStatus.Connected, session.CurrentState.Status);
        Assert.True(tunnel.IsRunning);
        Assert.NotNull(routes.LastConfiguration);
        Assert.Equal(TestTunnelLuid, routes.LastConfiguration!.TunnelInterfaceLuid);
        Assert.Equal(TestTunnelIndex, routes.LastConfiguration.TunnelInterfaceIndex);
        Assert.Equal(
            [IPAddress.Parse("10.8.0.1")],
            dns.LastConfiguration!.Servers);
    }

    [Fact]
    public async Task RouteFailureDisconnectsTunnelAndLeavesStateFaulted()
    {
        var log = new List<string>();
        var tunnel = new RecordingTunnelEngine(log);
        var routes = new RecordingRouteManager(log)
        {
            ApplyFailure = new InvalidOperationException("route denied")
        };
        var dns = new RecordingDnsManager(log);
        using var session = CreateSession(
            tunnel,
            routes,
            dns,
            new RecordingContextResolver(log));
        session.StateChanged += state => log.Add($"state:{state.Status}");

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => session.ConnectAsync(Profile()));

        Assert.Equal("route denied", failure.Message);
        Assert.Equal(
            [
                "state:Connecting",
                "tunnel.connect",
                "context.resolve",
                "route.apply",
                "route.reclaim",
                "tunnel.disconnect",
                "state:Faulted"
            ],
            log);
        Assert.Equal(VpnConnectionStatus.Faulted, session.CurrentState.Status);
        Assert.False(tunnel.IsRunning);
    }

    [Fact]
    public async Task TunnelFailureDoesNotReclaimNetworkThatWasNeverApplied()
    {
        var log = new List<string>();
        var tunnel = new RecordingTunnelEngine(log)
        {
            ConnectFailure = new InvalidOperationException("adapter unavailable")
        };
        var routes = new RecordingRouteManager(log);
        var dns = new RecordingDnsManager(log);
        using var session = CreateSession(
            tunnel,
            routes,
            dns,
            new RecordingContextResolver(log));
        session.StateChanged += state => log.Add($"state:{state.Status}");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => session.ConnectAsync(Profile()));

        Assert.Equal(
            [
                "state:Connecting",
                "tunnel.connect",
                "tunnel.disconnect",
                "state:Faulted"
            ],
            log);
        Assert.DoesNotContain(log, entry => entry.StartsWith("route.", StringComparison.Ordinal));
        Assert.DoesNotContain(log, entry => entry.StartsWith("dns.", StringComparison.Ordinal));
        Assert.Equal(VpnConnectionStatus.Faulted, session.CurrentState.Status);
    }

    [Fact]
    public async Task EndpointMismatchIsRejectedBeforeTheTunnelIsTouched()
    {
        var log = new List<string>();
        var tunnel = new RecordingTunnelEngine(log);
        using var session = CreateSession(
            tunnel,
            new RecordingRouteManager(log),
            new RecordingDnsManager(log),
            new RecordingContextResolver(log));
        var profilePath = await WriteProfileAsync();
        try
        {
            var controller = new VpnController(
                new ServiceProfileLoader(profilePath),
                session);

            var reply = await controller.ConnectAsync(new ConnectRequest
            {
                ServerEndpoint = "198.51.100.9:51820"
            });

            Assert.False(reply.Accepted);
            Assert.Contains("ServerEndpoint", reply.Message);
            Assert.Equal(0, tunnel.ConnectCount);
            Assert.Equal(VpnConnectionStatus.Disconnected, reply.State.Status);
        }
        finally
        {
            File.Delete(profilePath);
        }
    }

    [Fact]
    public async Task MissingProfileIsRejectedAndNamesTheExpectedPath()
    {
        var log = new List<string>();
        var tunnel = new RecordingTunnelEngine(log);
        using var session = CreateSession(
            tunnel,
            new RecordingRouteManager(log),
            new RecordingDnsManager(log),
            new RecordingContextResolver(log));
        var profilePath = Path.Combine(
            Path.GetTempPath(),
            "Wgnest.Service.Tests",
            Guid.NewGuid().ToString("N"),
            "active.conf");
        var controller = new VpnController(
            new ServiceProfileLoader(profilePath),
            session);

        var reply = await controller.ConnectAsync(new ConnectRequest());

        Assert.False(reply.Accepted);
        Assert.Contains(profilePath, reply.Message);
        Assert.Equal(0, tunnel.ConnectCount);
    }

    [Fact]
    public async Task StateStreamYieldsCurrentThenTransitionAndUnsubscribes()
    {
        var log = new List<string>();
        var tunnel = new RecordingTunnelEngine(log);
        using var session = CreateSession(
            tunnel,
            new RecordingRouteManager(log),
            new RecordingDnsManager(log),
            new RecordingContextResolver(log));

        using var cancellation = new CancellationTokenSource();
        await using var stream = session
            .SubscribeStateAsync(cancellation.Token)
            .GetAsyncEnumerator();

        Assert.True(await stream.MoveNextAsync());
        Assert.Equal(VpnConnectionStatus.Disconnected, stream.Current.Status);
        Assert.Equal(1, session.StateChangedSubscriberCount);

        tunnel.Emit(new VpnState
        {
            Status = VpnConnectionStatus.Connected,
            Message = "External transition",
            TimestampUtc = DateTime.UtcNow
        });

        Assert.True(await stream.MoveNextAsync());
        Assert.Equal(VpnConnectionStatus.Connected, stream.Current.Status);
        Assert.Equal("External transition", stream.Current.Message);

        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await stream.MoveNextAsync());
        await stream.DisposeAsync();

        Assert.Equal(0, session.StateChangedSubscriberCount);
    }

    [Fact]
    public async Task KillSwitchIsExplicitlyUnimplemented()
    {
        var log = new List<string>();
        using var session = CreateSession(
            new RecordingTunnelEngine(log),
            new RecordingRouteManager(log),
            new RecordingDnsManager(log),
            new RecordingContextResolver(log));
        var controller = new ServiceController(session);

        var failure = await Assert.ThrowsAsync<RpcException>(
            () => controller.SetKillSwitchAsync(
                new SetKillSwitchRequest { Enabled = true }));

        Assert.Equal(StatusCode.Unimplemented, failure.StatusCode);
        Assert.Contains("WFP kill switch", failure.Status.Detail);

        var status = await controller.GetStatusAsync();
        Assert.True(status.ServiceRunning);
        Assert.False(status.KillSwitchEnabled);
        Assert.Equal(VpnConnectionStatus.Disconnected, status.VpnState.Status);
    }

    private static VpnSession CreateSession(
        RecordingTunnelEngine tunnel,
        RecordingRouteManager routes,
        RecordingDnsManager dns,
        RecordingContextResolver resolver)
        => new(
            tunnel,
            new NetworkConfigurator(routes, dns),
            resolver,
            NullLogger<VpnSession>.Instance);

    private static TunnelConfiguration Profile()
        => TunnelConfiguration.Parse(TestProfile.ClientConfig);

    private static async Task<string> WriteProfileAsync()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "Wgnest.Service.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "active.conf");
        await File.WriteAllTextAsync(path, TestProfile.ClientConfig);
        return path;
    }

    private const ulong TestTunnelLuid = 0x0000_0001_0000_0002;
    private const uint TestTunnelIndex = 12;

    private static class TestProfile
    {
        private static readonly string PrivateKey = CreateKey(0x11);
        private static readonly string PublicKey = CreateKey(0x22);
        private static readonly string PresharedKey = CreateKey(0x33);

        public static string ClientConfig => $"""
            [Interface]
            PrivateKey = {PrivateKey}
            Address = 10.8.0.2/32
            DNS = 10.8.0.1

            [Peer]
            PublicKey = {PublicKey}
            PresharedKey = {PresharedKey}
            AllowedIPs = 0.0.0.0/0
            Endpoint = 203.0.113.10:51820
            """;

        private static string CreateKey(byte fillByte)
            => Convert.ToBase64String(
                Enumerable.Repeat(fillByte, 32).ToArray());
    }

    private sealed class RecordingTunnelEngine : ITunnelEngine
    {
        private readonly List<string> _log;

        public RecordingTunnelEngine(List<string> log)
        {
            _log = log;
        }

        public bool IsRunning { get; private set; }

        public ulong AdapterLuid { get; set; } = TestTunnelLuid;

        public uint AdapterIndex { get; set; } = TestTunnelIndex;

        public int ConnectCount { get; private set; }

        public Exception? ConnectFailure { get; init; }

        public event Action<VpnState>? StateChanged;

        public Task ConnectAsync(
            TunnelConfiguration configuration,
            CancellationToken cancellationToken = default)
        {
            ConnectCount++;
            _log.Add("tunnel.connect");

            if (ConnectFailure is not null)
            {
                return Task.FromException(ConnectFailure);
            }

            IsRunning = true;
            StateChanged?.Invoke(new VpnState
            {
                Status = VpnConnectionStatus.Connecting,
                Message = "Connecting"
            });
            StateChanged?.Invoke(new VpnState
            {
                Status = VpnConnectionStatus.Connected,
                Message = "Connected"
            });
            return Task.CompletedTask;
        }

        public Task DisconnectAsync(CancellationToken cancellationToken = default)
        {
            _log.Add("tunnel.disconnect");
            IsRunning = false;
            StateChanged?.Invoke(new VpnState
            {
                Status = VpnConnectionStatus.Disconnected,
                Message = "Disconnected"
            });
            return Task.CompletedTask;
        }

        public Task<VpnState> GetStateAsync(
            CancellationToken cancellationToken = default)
            => Task.FromResult(new VpnState
            {
                Status = IsRunning
                    ? VpnConnectionStatus.Connected
                    : VpnConnectionStatus.Disconnected
            });

        public void Emit(VpnState state)
            => StateChanged?.Invoke(state);
    }

    private sealed class RecordingRouteManager : IRouteManager
    {
        private readonly List<string> _log;

        public RecordingRouteManager(List<string> log)
        {
            _log = log;
        }

        public Exception? ApplyFailure { get; init; }

        public RouteConfiguration? LastConfiguration { get; private set; }

        public Task ApplyAsync(
            RouteConfiguration configuration,
            CancellationToken cancellationToken = default)
        {
            _log.Add("route.apply");
            LastConfiguration = configuration;
            return ApplyFailure is null
                ? Task.CompletedTask
                : Task.FromException(ApplyFailure);
        }

        public Task ReclaimAsync(CancellationToken cancellationToken = default)
        {
            _log.Add("route.reclaim");
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingDnsManager : IDnsManager
    {
        private readonly List<string> _log;

        public RecordingDnsManager(List<string> log)
        {
            _log = log;
        }

        public DnsConfiguration? LastConfiguration { get; private set; }

        public Task ApplyAsync(
            DnsConfiguration configuration,
            CancellationToken cancellationToken = default)
        {
            _log.Add("dns.apply");
            LastConfiguration = configuration;
            return Task.CompletedTask;
        }

        public Task ReclaimAsync(CancellationToken cancellationToken = default)
        {
            _log.Add("dns.reclaim");
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingContextResolver : INetworkContextResolver
    {
        private readonly List<string> _log;

        public RecordingContextResolver(List<string> log)
        {
            _log = log;
        }

        public Task<NetworkContext> ResolveAsync(
            string serverEndpoint,
            ulong tunnelInterfaceLuid,
            uint tunnelInterfaceIndex,
            CancellationToken cancellationToken = default)
        {
            _log.Add("context.resolve");
            return Task.FromResult(new NetworkContext(
                IPAddress.Parse("203.0.113.10"),
                IPAddress.Parse("192.168.1.1"),
                0x0000_0003_0000_0004,
                7,
                null));
        }
    }
}
