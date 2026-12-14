using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Wgnest.App.Ipc;
using Wgnest.App.Threading;
using Wgnest.Contracts;

namespace Wgnest.App.ViewModels;

public sealed class MainWindowViewModel : ObservableObject, IAsyncDisposable
{
    public const string ServiceUnavailableMessage =
        "The Wgnest service is not running. Start the Windows service, then retry.";

    public const string NoProfileMessage = "Select a VPN profile before connecting.";

    private readonly Func<IWgnestIpcClient> _clientFactory;
    private readonly IUiDispatcher _dispatcher;
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly CancellationTokenSource _lifetimeCancellation = new();

    private IWgnestIpcClient? _client;
    private CancellationTokenSource? _subscriptionCancellation;
    private Task? _subscriptionTask;
    private VpnProfile? _selectedProfile;
    private ServiceStatus? _serviceStatus;
    private VpnState? _vpnState;
    private string _lastMessage = "Starting Wgnest...";
    private bool _hasError;
    private bool _isServiceAvailable;
    private bool _isBusy;
    private bool _disposed;

    public MainWindowViewModel(
        Func<IWgnestIpcClient> clientFactory,
        IUiDispatcher dispatcher,
        IEnumerable<VpnProfile>? profiles = null)
    {
        _clientFactory = clientFactory;
        _dispatcher = dispatcher;

        Profiles = new ObservableCollection<VpnProfile>(
            profiles ?? Array.Empty<VpnProfile>());
        _selectedProfile = Profiles.FirstOrDefault();

        ConnectCommand = new AsyncRelayCommand(ConnectAsync, () => CanConnect);
        DisconnectCommand = new AsyncRelayCommand(
            DisconnectAsync,
            () => CanDisconnect);
        RetryCommand = new AsyncRelayCommand(RetryAsync, () => CanRetry);
    }

    public ObservableCollection<VpnProfile> Profiles { get; }

    public IAsyncRelayCommand ConnectCommand { get; }

    public IAsyncRelayCommand DisconnectCommand { get; }

    public IAsyncRelayCommand RetryCommand { get; }

    public VpnProfile? SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (SetProperty(ref _selectedProfile, value))
            {
                OnPropertyChanged(nameof(ProfileSummary));
                RefreshCommands();
            }
        }
    }

    public ServiceStatus? ServiceStatus
    {
        get => _serviceStatus;
        private set
        {
            if (SetProperty(ref _serviceStatus, value))
            {
                OnPropertyChanged(nameof(ServiceVersion));
            }
        }
    }

    public VpnState? VpnState
    {
        get => _vpnState;
        private set
        {
            if (SetProperty(ref _vpnState, value))
            {
                OnPropertyChanged(nameof(StatusLine));
                RefreshCommands();
            }
        }
    }

    public string LastMessage
    {
        get => _lastMessage;
        private set => SetProperty(ref _lastMessage, value);
    }

    public bool HasError
    {
        get => _hasError;
        private set => SetProperty(ref _hasError, value);
    }

    public bool IsServiceAvailable
    {
        get => _isServiceAvailable;
        private set
        {
            if (SetProperty(ref _isServiceAvailable, value))
            {
                OnPropertyChanged(nameof(StatusLine));
                RefreshCommands();
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                RefreshCommands();
            }
        }
    }

    public string ProfileSummary
        => SelectedProfile?.Summary ?? "No profiles are configured.";

    public string ServiceVersion => ServiceStatus?.Version ?? "unknown";

    public string StatusLine
    {
        get
        {
            if (!IsServiceAvailable)
            {
                return "Service unavailable";
            }

            if (VpnState is null)
            {
                return "Service ready";
            }

            return VpnState.Status switch
            {
                VpnConnectionStatus.Disconnected => "VPN disconnected",
                VpnConnectionStatus.Connecting => "VPN connecting",
                VpnConnectionStatus.Connected => "VPN connected",
                VpnConnectionStatus.Disconnecting => "VPN disconnecting",
                VpnConnectionStatus.Faulted => "VPN faulted",
                _ => "VPN state unknown"
            };
        }
    }

    public bool CanConnect
        => !IsBusy
           && IsServiceAvailable
           && SelectedProfile is not null
           && VpnState?.Status is null
               or VpnConnectionStatus.Disconnected
               or VpnConnectionStatus.Faulted;

    public bool CanDisconnect
        => !IsBusy
           && IsServiceAvailable
           && VpnState?.Status is VpnConnectionStatus.Connecting
               or VpnConnectionStatus.Connected
               or VpnConnectionStatus.Faulted;

    public bool CanRetry
        => !IsBusy && (!IsServiceAvailable || HasError);

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await ConnectToServiceAsync(cancellationToken).ConfigureAwait(true);
    }

    private async Task ConnectToServiceAsync(CancellationToken cancellationToken)
    {
        if (_disposed)
        {
            return;
        }

        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        IWgnestIpcClient? candidate = null;

        try
        {
            IsBusy = true;
            SetMessage("Connecting to the Wgnest service...", isError: false);

            await StopSubscriptionAsync().ConfigureAwait(true);
            await DisposeClientAsync().ConfigureAwait(true);

            candidate = _clientFactory();
            var status = await candidate
                .GetStatusAsync(cancellationToken)
                .ConfigureAwait(true);

            _client = candidate;
            candidate = null;
            ServiceStatus = status;
            IsServiceAvailable = status.ServiceRunning;
            ApplyVpnState(status.VpnState);

            if (status.ServiceRunning)
            {
                SetMessage("Connected to the Wgnest service.", isError: false);
                StartSubscription(_client);
            }
            else
            {
                SetMessage(
                    "The Wgnest service reports that it is not running.",
                    isError: true);
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested
                  || _lifetimeCancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            IsServiceAvailable = false;
            ServiceStatus = null;
            SetMessage(
                ServiceFailureClassifier.IsServiceUnavailable(exception)
                    ? ServiceUnavailableMessage
                    : $"Could not contact the Wgnest service: {exception.Message}",
                isError: true);
        }
        finally
        {
            if (candidate is not null)
            {
                await candidate.DisposeAsync().ConfigureAwait(true);
            }

            IsBusy = false;
            _operationGate.Release();
        }
    }

    private async Task ConnectAsync()
    {
        if (!CanConnect || SelectedProfile is null)
        {
            if (SelectedProfile is null)
            {
                SetMessage(NoProfileMessage, isError: true);
            }

            return;
        }

        try
        {
            await _operationGate.WaitAsync(_lifetimeCancellation.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            if (_client is null || !IsServiceAvailable)
            {
                SetMessage(ServiceUnavailableMessage, isError: true);
                return;
            }

            IsBusy = true;
            SetMessage("Connecting...", isError: false);

            var reply = await _client
                .ConnectAsync(SelectedProfile.CreateConnectRequest(), _lifetimeCancellation.Token)
                .ConfigureAwait(true);

            ApplyVpnState(reply.State);
            SetMessage(
                string.IsNullOrWhiteSpace(reply.Message)
                    ? (reply.Accepted
                        ? "Connected."
                        : "The connection request was not accepted.")
                    : reply.Message,
                isError: !reply.Accepted);
        }
        catch (OperationCanceledException)
            when (_lifetimeCancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            await HandleOperationFailureAsync(exception).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
            _operationGate.Release();
        }
    }

    private async Task DisconnectAsync()
    {
        if (!CanDisconnect)
        {
            return;
        }

        try
        {
            await _operationGate.WaitAsync(_lifetimeCancellation.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            if (_client is null || !IsServiceAvailable)
            {
                SetMessage(ServiceUnavailableMessage, isError: true);
                return;
            }

            IsBusy = true;
            SetMessage("Disconnecting...", isError: false);
            await _client.DisconnectAsync(_lifetimeCancellation.Token).ConfigureAwait(true);
            SetMessage("Disconnect requested.", isError: false);
        }
        catch (OperationCanceledException)
            when (_lifetimeCancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            await HandleOperationFailureAsync(exception).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
            _operationGate.Release();
        }
    }

    private async Task RetryAsync()
    {
        if (!CanRetry)
        {
            return;
        }

        await ConnectToServiceAsync(_lifetimeCancellation.Token).ConfigureAwait(true);
    }

    private async Task HandleOperationFailureAsync(Exception exception)
    {
        if (ServiceFailureClassifier.IsServiceUnavailable(exception))
        {
            IsServiceAvailable = false;
            await StopSubscriptionAsync().ConfigureAwait(true);
            SetMessage(ServiceUnavailableMessage, isError: true);
            return;
        }

        SetMessage($"VPN operation failed: {exception.Message}", isError: true);
    }

    private void StartSubscription(IWgnestIpcClient client)
    {
        _subscriptionCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            _lifetimeCancellation.Token);
        var cancellationToken = _subscriptionCancellation.Token;
        _subscriptionTask = Task.Run(
            () => PumpSubscriptionAsync(client, cancellationToken),
            CancellationToken.None);
    }

    private async Task PumpSubscriptionAsync(
        IWgnestIpcClient client,
        CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var state in client
                .SubscribeStateAsync(cancellationToken)
                .ConfigureAwait(false))
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                _dispatcher.Post(() => ApplyVpnState(state));
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _dispatcher.Post(
                () => HandleSubscriptionFailure(exception, cancellationToken));
        }
    }

    private void HandleSubscriptionFailure(
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (_disposed || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        IsServiceAvailable = false;
        SetMessage(
            ServiceFailureClassifier.IsServiceUnavailable(exception)
                ? ServiceUnavailableMessage
                : $"The VPN state stream stopped: {exception.Message}",
            isError: true);
    }

    private void ApplyVpnState(VpnState? state)
    {
        if (state is null)
        {
            return;
        }

        VpnState = state;

        if (!string.IsNullOrWhiteSpace(state.Message))
        {
            SetMessage(state.Message, isError: state.Status == VpnConnectionStatus.Faulted);
        }
    }

    private void SetMessage(string message, bool isError)
    {
        LastMessage = message;
        HasError = isError;
        RefreshCommands();
    }

    private void RefreshCommands()
    {
        ConnectCommand.NotifyCanExecuteChanged();
        DisconnectCommand.NotifyCanExecuteChanged();
        RetryCommand.NotifyCanExecuteChanged();
    }

    private async Task StopSubscriptionAsync()
    {
        var cancellation = _subscriptionCancellation;
        var subscriptionTask = _subscriptionTask;
        _subscriptionCancellation = null;
        _subscriptionTask = null;

        if (cancellation is null)
        {
            return;
        }

        await cancellation.CancelAsync().ConfigureAwait(true);

        if (subscriptionTask is not null)
        {
            try
            {
                await subscriptionTask.ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
            }
        }

        cancellation.Dispose();
    }

    private async Task DisposeClientAsync()
    {
        if (_client is null)
        {
            return;
        }

        await _client.DisposeAsync().ConfigureAwait(true);
        _client = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _lifetimeCancellation.CancelAsync().ConfigureAwait(true);
        await _operationGate.WaitAsync(CancellationToken.None).ConfigureAwait(true);
        await StopSubscriptionAsync().ConfigureAwait(true);
        await DisposeClientAsync().ConfigureAwait(true);
        _lifetimeCancellation.Dispose();
        _operationGate.Dispose();
    }
}
