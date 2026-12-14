using System.Net;
using System.Threading.Channels;
using Wgnest.Contracts;
using Wgnest.Network;
using Wgnest.Tunnel;

namespace Wgnest.Service;

public sealed class VpnSession : IDisposable
{
    private readonly ITunnelEngine _tunnel;
    private readonly NetworkConfigurator _network;
    private readonly INetworkContextResolver _contextResolver;
    private readonly ILogger<VpnSession> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _stateGate = new();

    private Action<VpnState>? _stateChanged;
    private VpnState _state = new()
    {
        Status = VpnConnectionStatus.Disconnected,
        TimestampUtc = DateTime.UtcNow,
        Message = "Disconnected"
    };
    private bool _drivingTransition;
    private bool _networkApplied;
    private bool _tunnelSubscribed;
    private bool _disposed;

    public VpnSession(
        ITunnelEngine tunnel,
        NetworkConfigurator network,
        INetworkContextResolver contextResolver,
        ILogger<VpnSession> logger)
    {
        ArgumentNullException.ThrowIfNull(tunnel);
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(contextResolver);
        ArgumentNullException.ThrowIfNull(logger);

        _tunnel = tunnel;
        _network = network;
        _contextResolver = contextResolver;
        _logger = logger;
        SubscribeToTunnel();
    }

    public VpnState CurrentState
    {
        get
        {
            lock (_stateGate)
            {
                return Clone(_state);
            }
        }
    }

    public int StateChangedSubscriberCount
    {
        get
        {
            lock (_stateGate)
            {
                return _stateChanged?.GetInvocationList().Length ?? 0;
            }
        }
    }

    public event Action<VpnState> StateChanged
    {
        add
        {
            lock (_stateGate)
            {
                _stateChanged += value;
            }
        }
        remove
        {
            lock (_stateGate)
            {
                _stateChanged -= value;
            }
        }
    }

    public async Task ConnectAsync(
        TunnelConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            BeginTransition();
            SetState(
                VpnConnectionStatus.Connecting,
                "Connecting",
                configuration.ServerEndpoint);

            var networkApplied = false;
            try
            {
                await _tunnel.ConnectAsync(configuration, cancellationToken)
                    .ConfigureAwait(false);

                if (_tunnel.AdapterLuid == 0 || _tunnel.AdapterIndex == 0)
                {
                    throw new InvalidOperationException(
                        "The tunnel engine did not supply a usable adapter LUID/index.");
                }

                var context = await _contextResolver.ResolveAsync(
                        configuration.ServerEndpoint,
                        _tunnel.AdapterLuid,
                        _tunnel.AdapterIndex,
                        cancellationToken)
                    .ConfigureAwait(false);

                var networkConfiguration = new NetworkConfiguration(
                    _tunnel.AdapterLuid,
                    _tunnel.AdapterIndex,
                    context.PhysicalInterfaceLuid,
                    context.PhysicalInterfaceIndex,
                    context.ServerEndpointAddress,
                    context.PhysicalNextHop,
                    ParseDnsServers(configuration),
                    context.EndpointHostName);

                await _network.ApplyAsync(networkConfiguration, cancellationToken)
                    .ConfigureAwait(false);

                networkApplied = true;
                _networkApplied = true;
                SetState(
                    VpnConnectionStatus.Connected,
                    "Connected",
                    configuration.ServerEndpoint);
            }
            catch (Exception failure)
            {
                var rollbackFailures = new List<Exception>();

                if (networkApplied)
                {
                    try
                    {
                        await _network.ReclaimAsync(CancellationToken.None)
                            .ConfigureAwait(false);
                        _networkApplied = false;
                    }
                    catch (Exception reclaimFailure)
                    {
                        rollbackFailures.Add(reclaimFailure);
                    }
                }

                try
                {
                    await _tunnel.DisconnectAsync(CancellationToken.None)
                        .ConfigureAwait(false);
                }
                catch (Exception tunnelFailure)
                {
                    rollbackFailures.Add(tunnelFailure);
                }

                SetState(
                    VpnConnectionStatus.Faulted,
                    failure.Message,
                    configuration.ServerEndpoint);
                _logger.LogError(
                    "VPN connect failed for endpoint {Endpoint}: {Message}",
                    configuration.ServerEndpoint,
                    failure.Message);

                if (rollbackFailures.Count > 0)
                {
                    rollbackFailures.Insert(0, failure);
                    throw new AggregateException(
                        "VPN connect failed and rollback also failed.",
                        rollbackFailures);
                }

                throw;
            }
            finally
            {
                EndTransition();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            BeginTransition();
            var endpoint = CurrentState.ServerEndpoint;
            SetState(VpnConnectionStatus.Disconnecting, "Disconnecting", endpoint);

            var failures = new List<Exception>();
            if (_networkApplied)
            {
                try
                {
                    await _network.ReclaimAsync(CancellationToken.None)
                        .ConfigureAwait(false);
                    _networkApplied = false;
                }
                catch (Exception reclaimFailure)
                {
                    failures.Add(reclaimFailure);
                }
            }

            try
            {
                await _tunnel.DisconnectAsync(CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception tunnelFailure)
            {
                failures.Add(tunnelFailure);
            }

            if (failures.Count > 0)
            {
                SetState(
                    VpnConnectionStatus.Faulted,
                    string.Join("; ", failures.Select(failure => failure.Message)),
                    endpoint);

                if (failures.Count == 1)
                {
                    throw failures[0];
                }

                throw new AggregateException(
                    "VPN disconnect failed.",
                    failures);
            }

            SetState(VpnConnectionStatus.Disconnected, "Disconnected");
        }
        finally
        {
            EndTransition();
            _gate.Release();
        }
    }

    public async IAsyncEnumerable<VpnState> SubscribeStateAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation]
        CancellationToken cancellationToken = default)
    {
        var channel = Channel.CreateUnbounded<VpnState>(
            new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false,
                AllowSynchronousContinuations = false
            });

        void Handler(VpnState state)
            => channel.Writer.TryWrite(Clone(state));

        lock (_stateGate)
        {
            _stateChanged += Handler;
            channel.Writer.TryWrite(Clone(_state));
        }

        try
        {
            await foreach (var state in channel.Reader
                               .ReadAllAsync(cancellationToken)
                               .ConfigureAwait(false))
            {
                yield return state;
            }
        }
        finally
        {
            lock (_stateGate)
            {
                _stateChanged -= Handler;
            }

            channel.Writer.TryComplete();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_tunnelSubscribed)
        {
            _tunnel.StateChanged -= OnTunnelStateChanged;
            _tunnelSubscribed = false;
        }

        lock (_stateGate)
        {
            _stateChanged = null;
        }

        _gate.Dispose();
    }

    private void SubscribeToTunnel()
    {
        if (_tunnelSubscribed)
        {
            return;
        }

        _tunnel.StateChanged += OnTunnelStateChanged;
        _tunnelSubscribed = true;
    }

    private void OnTunnelStateChanged(VpnState state)
    {
        lock (_stateGate)
        {
            if (_drivingTransition)
            {
                return;
            }

            _state = Clone(state);
        }

        Publish(state);
    }

    private void BeginTransition()
    {
        lock (_stateGate)
        {
            _drivingTransition = true;
        }
    }

    private void EndTransition()
    {
        lock (_stateGate)
        {
            _drivingTransition = false;
        }
    }

    private void SetState(
        VpnConnectionStatus status,
        string message,
        string? serverEndpoint = null)
    {
        VpnState state;
        lock (_stateGate)
        {
            if (_state.Status == status &&
                _state.Message == message &&
                (serverEndpoint is null ||
                 _state.ServerEndpoint == serverEndpoint))
            {
                return;
            }

            state = new VpnState
            {
                Status = status,
                Message = message,
                ServerEndpoint = serverEndpoint ?? _state.ServerEndpoint,
                TimestampUtc = DateTime.UtcNow
            };
            _state = state;
        }

        Publish(state);
    }

    private void Publish(VpnState state)
    {
        Action<VpnState>? handlers;
        lock (_stateGate)
        {
            handlers = _stateChanged;
        }

        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action<VpnState>)handler)(state);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    exception,
                    "A VPN state subscriber failed while handling {Status}.",
                    state.Status);
            }
        }
    }

    private static IReadOnlyList<IPAddress> ParseDnsServers(
        TunnelConfiguration configuration)
    {
        var values = configuration.DnsServers.Count > 0
            ? configuration.DnsServers
            : string.IsNullOrWhiteSpace(configuration.DnsServer)
                ? []
                : [configuration.DnsServer];

        if (values.Count == 0)
        {
            throw new InvalidOperationException(
                "The active WireGuard profile has no DNS server; connecting " +
                "without NRPT is not permitted.");
        }

        var servers = new List<IPAddress>(values.Count);
        foreach (var value in values)
        {
            if (!IPAddress.TryParse(value, out var address))
            {
                throw new InvalidOperationException(
                    $"The active WireGuard profile DNS server '{value}' is not " +
                    "a valid IP address.");
            }

            servers.Add(address);
        }

        return servers;
    }

    private static VpnState Clone(VpnState state)
        => new()
        {
            Status = state.Status,
            ServerEndpoint = state.ServerEndpoint,
            TimestampUtc = state.TimestampUtc,
            Message = state.Message
        };
}
