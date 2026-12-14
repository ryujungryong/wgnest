using Wgnest.Contracts;
using Wgnest.Tunnel.Native;

namespace Wgnest.Tunnel;

public sealed class WireGuardTunnelEngine : ITunnelEngine
{
    private const int ErrorFileNotFound = 2;
    private const int ErrorInvalidHandle = 6;
    private const int ErrorAlreadyExists = 183;

    private readonly IWireGuardNativeApi _nativeApi;
    private readonly IAdapterAddressConfigurator _addressConfigurator;
    private readonly IAdapterIdentityResolver _identityResolver;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private WireGuardAdapterHandle _adapter;
    private ulong _adapterLuid;
    private uint _adapterIndex;
    private string _serverEndpoint = "";
    private VpnConnectionStatus _status = VpnConnectionStatus.Disconnected;
    private string _message = "Disconnected";

    public WireGuardTunnelEngine()
        : this(
            new WireGuardNativeApi(),
            new WindowsAdapterAddressConfigurator(),
            new WindowsAdapterIdentityResolver())
    {
    }

    public WireGuardTunnelEngine(IWireGuardNativeApi nativeApi)
        : this(
            nativeApi,
            new WindowsAdapterAddressConfigurator(),
            new WindowsAdapterIdentityResolver())
    {
    }

    public WireGuardTunnelEngine(
        IWireGuardNativeApi nativeApi,
        IAdapterAddressConfigurator addressConfigurator)
        : this(
            nativeApi,
            addressConfigurator,
            new WindowsAdapterIdentityResolver())
    {
    }

    internal WireGuardTunnelEngine(
        IWireGuardNativeApi nativeApi,
        IAdapterAddressConfigurator addressConfigurator,
        IAdapterIdentityResolver identityResolver)
    {
        ArgumentNullException.ThrowIfNull(nativeApi);
        ArgumentNullException.ThrowIfNull(addressConfigurator);
        ArgumentNullException.ThrowIfNull(identityResolver);
        _nativeApi = nativeApi;
        _addressConfigurator = addressConfigurator;
        _identityResolver = identityResolver;
    }

    public bool IsRunning =>
        _status == VpnConnectionStatus.Connected && !_adapter.IsNull;

    public ulong AdapterLuid => _adapter.IsNull ? 0 : _adapterLuid;

    public uint AdapterIndex => _adapter.IsNull ? 0 : _adapterIndex;

    public event Action<VpnState>? StateChanged;

    public async Task ConnectAsync(
        TunnelConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (_status == VpnConnectionStatus.Connected &&
                !_adapter.IsNull)
            {
                return;
            }

            if (!_adapter.IsNull)
            {
                var staleAdapterFailure = ReleaseAdapter();
                if (staleAdapterFailure is not null)
                {
                    SetState(
                        VpnConnectionStatus.Faulted,
                        staleAdapterFailure.Message);
                    throw staleAdapterFailure;
                }
            }

            _nativeApi.EnsureNativeDependencies();
            var nativeConfiguration =
                WireGuardNativeConfigurationTranslator.Translate(configuration);

            _serverEndpoint = configuration.ServerEndpoint;
            SetState(
                VpnConnectionStatus.Connecting,
                "Connecting",
                configuration.ServerEndpoint);

            try
            {
                var adapterName = string.IsNullOrWhiteSpace(
                    configuration.AdapterName)
                    ? TunnelConfiguration.DefaultAdapterName
                    : configuration.AdapterName;

                WireGuardAdapterHandle adapter;
                try
                {
                    adapter = _nativeApi.CreateAdapter(
                        adapterName,
                        configuration.AdapterGuid);
                }
                catch (NativeOperationException exception)
                    when (exception.Win32Error == ErrorAlreadyExists)
                {
                    adapter = _nativeApi.OpenAdapter(adapterName);
                }

                if (adapter.IsNull)
                {
                    throw new NativeOperationException(
                        nameof(WireGuardApi.WireGuardCreateAdapter),
                        0,
                        NativeDependencyPaths.WireGuardFileName);
                }

                _adapter = adapter;

                var identity = _identityResolver.Resolve(adapterName);
                _adapterLuid = identity.Luid;
                _adapterIndex = identity.Index;

                _nativeApi.SetConfiguration(adapter, nativeConfiguration);
                _nativeApi.SetAdapterLogging(
                    adapter,
                    WireGuardAdapterLogState.OnWithPrefix);
                _nativeApi.SetAdapterState(
                    adapter,
                    WireGuardAdapterState.Up);
                await _addressConfigurator.ApplyAsync(
                        adapterName,
                        GetInterfaceAddresses(configuration),
                        cancellationToken)
                    .ConfigureAwait(false);

                var actualState = _nativeApi.GetAdapterState(adapter);
                if (actualState != WireGuardAdapterState.Up)
                {
                    throw new NativeOperationException(
                        nameof(WireGuardApi.WireGuardGetAdapterState),
                        0,
                        NativeDependencyPaths.WireGuardFileName);
                }

                SetState(
                    VpnConnectionStatus.Connected,
                    "Connected",
                    configuration.ServerEndpoint);
            }
            catch (Exception exception)
            {
                var cleanupFailure = ReleaseAdapter();
                SetState(
                    VpnConnectionStatus.Faulted,
                    exception.Message,
                    configuration.ServerEndpoint);

                if (cleanupFailure is not null)
                {
                    throw new AggregateException(
                        "Tunnel connection failed and adapter cleanup also failed.",
                        exception,
                        cleanupFailure);
                }

                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DisconnectAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (_adapter.IsNull)
            {
                SetState(
                    VpnConnectionStatus.Disconnected,
                    "Disconnected");
                return;
            }

            SetState(
                VpnConnectionStatus.Disconnecting,
                "Disconnecting",
                _serverEndpoint);

            var failure = ReleaseAdapter();
            if (failure is not null)
            {
                SetState(
                    VpnConnectionStatus.Faulted,
                    failure.Message,
                    _serverEndpoint);
                throw failure;
            }

            SetState(
                VpnConnectionStatus.Disconnected,
                "Disconnected");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<VpnState> GetStateAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!_adapter.IsNull)
            {
                var adapterState = _nativeApi.GetAdapterState(_adapter);
                if (adapterState == WireGuardAdapterState.Up)
                {
                    SetState(
                        VpnConnectionStatus.Connected,
                        "Connected",
                        _serverEndpoint);
                }
                else
                {
                    SetState(
                        VpnConnectionStatus.Disconnected,
                        "Disconnected");
                }
            }

            return CreateState();
        }
        finally
        {
            _gate.Release();
        }
    }

    private static IReadOnlyList<string> GetInterfaceAddresses(
        TunnelConfiguration configuration)
    {
        if (configuration.Addresses.Count > 0)
        {
            return configuration.Addresses;
        }

        return string.IsNullOrWhiteSpace(configuration.AssignedAddress)
            ? []
            : [configuration.AssignedAddress];
    }

    private NativeOperationException? ReleaseAdapter()
    {
        var adapter = _adapter;
        _adapter = default;
        _adapterLuid = 0;
        _adapterIndex = 0;
        _serverEndpoint = "";

        if (adapter.IsNull)
        {
            return null;
        }

        NativeOperationException? failure = null;
        try
        {
            _nativeApi.SetAdapterState(adapter, WireGuardAdapterState.Down);
        }
        catch (NativeOperationException exception)
            when (exception.Win32Error is ErrorFileNotFound or ErrorInvalidHandle)
        {
            // The adapter is already gone; closing the stale handle is sufficient.
        }
        catch (NativeOperationException exception)
        {
            failure = exception;
        }

        try
        {
            _nativeApi.CloseAdapter(adapter);
        }
        catch (NativeOperationException exception)
        {
            failure ??= exception;
        }

        return failure;
    }

    private VpnState CreateState()
        => new()
        {
            Status = _status,
            ServerEndpoint = _serverEndpoint,
            TimestampUtc = DateTime.UtcNow,
            Message = _message
        };

    private void SetState(
        VpnConnectionStatus status,
        string message,
        string? serverEndpoint = null)
    {
        if (_status == status && _message == message)
        {
            return;
        }

        _status = status;
        _message = message;

        if (serverEndpoint is not null)
        {
            _serverEndpoint = serverEndpoint;
        }

        var state = CreateState();
        try
        {
            StateChanged?.Invoke(state);
        }
        catch
        {
            // State observers must not break the tunnel state machine.
        }
    }
}
