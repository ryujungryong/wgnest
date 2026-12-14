using System.Collections.Concurrent;
using ProtoBuf.Grpc;
using Wgnest.App.Ipc;
using Wgnest.App.Profiles;
using Wgnest.App.Threading;
using Wgnest.App.ViewModels;
using Wgnest.Contracts;
using Xunit;

namespace Wgnest.App.Tests;

public sealed class MainWindowViewModelTests
{
    private static readonly VpnProfile TestProfile = new(
        "Test profile",
        new ConnectRequest
        {
            ServerEndpoint = "vpn.example.test:51820",
            ServerPublicKey = "test-public-key",
            AssignedAddress = "10.8.0.2/32",
            DnsServer = "1.1.1.1"
        });

    [Fact]
    public async Task StateTransitionUpdatesButtonAvailability()
    {
        var fake = new FakeIpcClient
        {
            Status = CreateStatus(VpnConnectionStatus.Disconnected)
        };
        fake.States.Add(new VpnState
        {
            Status = VpnConnectionStatus.Connected,
            Message = "connected"
        });

        await using var viewModel = CreateViewModel(fake, new InlineDispatcher());

        await viewModel.InitializeAsync();
        await fake.SubscriptionCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(VpnConnectionStatus.Connected, viewModel.VpnState?.Status);
        Assert.False(viewModel.ConnectCommand.CanExecute(null));
        Assert.True(viewModel.DisconnectCommand.CanExecute(null));
    }

    [Fact]
    public async Task ConnectFailureSurfacesMessageAndReenablesRetry()
    {
        const string rejection = "The service rejected this profile.";
        var fake = new FakeIpcClient
        {
            Status = CreateStatus(VpnConnectionStatus.Disconnected),
            ConnectReply = new ConnectReply
            {
                Accepted = false,
                Message = rejection,
                State = new VpnState
                {
                    Status = VpnConnectionStatus.Faulted,
                    Message = rejection
                }
            }
        };

        await using var viewModel = CreateViewModel(fake, new InlineDispatcher());

        await viewModel.InitializeAsync();
        await fake.SubscriptionCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(viewModel.ConnectCommand.CanExecute(null));
        await viewModel.ConnectCommand.ExecuteAsync(null);

        Assert.Equal(rejection, viewModel.LastMessage);
        Assert.True(viewModel.HasError);
        Assert.True(viewModel.RetryCommand.CanExecute(null));
    }

    [Fact]
    public async Task SubscriptionUpdateIsMarshaledAndDoesNotDeadlock()
    {
        var fake = new FakeIpcClient
        {
            Status = CreateStatus(VpnConnectionStatus.Disconnected)
        };
        fake.States.Add(new VpnState
        {
            Status = VpnConnectionStatus.Connected,
            Message = "connected"
        });

        var dispatcher = new QueueDispatcher();
        await using var viewModel = CreateViewModel(fake, dispatcher);

        await viewModel.InitializeAsync();

        // The subscription finishes only because the pump posts instead of
        // blocking on the dispatcher queue.
        await fake.SubscriptionCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(VpnConnectionStatus.Disconnected, viewModel.VpnState?.Status);

        dispatcher.RunAll();
        Assert.Equal(VpnConnectionStatus.Connected, viewModel.VpnState?.Status);
    }

    [Fact]
    public async Task ServiceAbsentPathProducesExactMessageAndKeepsRetry()
    {
        var fake = new FakeIpcClient
        {
            StatusException = new IOException(
                "The named pipe could not be opened.")
        };

        await using var viewModel = CreateViewModel(fake, new InlineDispatcher());

        await viewModel.InitializeAsync();

        Assert.Equal(
            "The Wgnest service is not running. Start the Windows service, then retry.",
            viewModel.LastMessage);
        Assert.False(viewModel.IsServiceAvailable);
        Assert.False(viewModel.ConnectCommand.CanExecute(null));
        Assert.True(viewModel.RetryCommand.CanExecute(null));
    }

    [Fact]
    public async Task DisposeWhileConnectIsInFlightDoesNotThrow()
    {
        var fake = new FakeIpcClient
        {
            ConnectRelease = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var viewModel = CreateViewModel(fake, new InlineDispatcher());
        await viewModel.InitializeAsync();
        await fake.SubscriptionCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var connectTask = viewModel.ConnectCommand.ExecuteAsync(null);
        await fake.ConnectStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var disposeTask = viewModel.DisposeAsync().AsTask();
        fake.ConnectRelease.SetResult();

        await Task.WhenAll(connectTask, disposeTask).WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void ParseNullProfileReturnsEmpty()
    {
        Assert.Empty(ProfileCatalog.Parse("[null]"));
    }

    [Fact]
    public void ParseValidProfileAlongsideNullReturnsOneProfile()
    {
        var profile = Assert.Single(ProfileCatalog.Parse(
            """[null, {"Name":"Test profile","ServerEndpoint":"vpn.example.test:51820"}]"""));

        Assert.Equal("Test profile", profile.Name);
        Assert.Equal("vpn.example.test:51820", profile.CreateConnectRequest().ServerEndpoint);
    }

    private static MainWindowViewModel CreateViewModel(
        FakeIpcClient fake,
        IUiDispatcher dispatcher)
        => new(() => fake, dispatcher, [TestProfile]);

    private static ServiceStatus CreateStatus(VpnConnectionStatus status)
        => new()
        {
            ServiceRunning = true,
            KillSwitchEnabled = false,
            Version = "test",
            VpnState = new VpnState
            {
                Status = status,
                TimestampUtc = DateTime.UtcNow,
                Message = ""
            }
        };

    private sealed class InlineDispatcher : IUiDispatcher
    {
        public bool Post(Action action)
        {
            action();
            return true;
        }
    }

    private sealed class QueueDispatcher : IUiDispatcher
    {
        private readonly ConcurrentQueue<Action> _actions = new();

        public bool Post(Action action)
        {
            _actions.Enqueue(action);
            return true;
        }

        public void RunAll()
        {
            while (_actions.TryDequeue(out var action))
            {
                action();
            }
        }
    }

    private sealed class FakeIpcClient : IWgnestIpcClient
    {
        public ServiceStatus Status { get; set; } = CreateStatus(
            VpnConnectionStatus.Disconnected);

        public Exception? StatusException { get; set; }

        public ConnectReply ConnectReply { get; set; } = new()
        {
            Accepted = true,
            Message = "connected",
            State = new VpnState
            {
                Status = VpnConnectionStatus.Connected,
                Message = "connected"
            }
        };

        public List<VpnState> States { get; } = [];

        public TaskCompletionSource SubscriptionCompleted { get; } = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<ServiceStatus> GetStatusAsync(CallContext context = default)
            => StatusException is null
                ? Task.FromResult(Status)
                : Task.FromException<ServiceStatus>(StatusException);

        public Task SetKillSwitchAsync(
            SetKillSwitchRequest request,
            CallContext context = default)
            => Task.CompletedTask;

        public TaskCompletionSource ConnectStarted { get; } = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource? ConnectRelease { get; set; }

        public async Task<ConnectReply> ConnectAsync(
            ConnectRequest request,
            CallContext context = default)
        {
            ConnectStarted.TrySetResult();
            if (ConnectRelease is not null)
            {
                await ConnectRelease.Task.WaitAsync(context.CancellationToken);
            }

            return ConnectReply;
        }

        public Task DisconnectAsync(CallContext context = default)
            => Task.CompletedTask;

        public async IAsyncEnumerable<VpnState> SubscribeStateAsync(
            CallContext context = default)
        {
            foreach (var state in States)
            {
                await Task.Yield();
                yield return state;
            }

            SubscriptionCompleted.TrySetResult();
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
