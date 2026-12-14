using Wgnest.Contracts;
using Wgnest.Tunnel;
using Wgnest.Tunnel.Native;
using Xunit;

namespace Wgnest.Tunnel.Tests;

public sealed class WireGuardTunnelEngineTests
{
    [Fact]
    public async Task ConnectAndDisconnectAreIdempotent()
    {
        var native = new FakeNativeApi();
        var addresses = new FakeAdapterAddressConfigurator();
        var engine = new WireGuardTunnelEngine(
            native,
            addresses,
            new FakeAdapterIdentityResolver());
        var configuration = WireGuardConfigParser.Parse(
            TestWireGuardConfig.RealisticClientConfig);

        await engine.ConnectAsync(configuration);
        await engine.ConnectAsync(configuration);

        Assert.True(engine.IsRunning);
        Assert.Equal(1, native.EnsureDependencyCount);
        Assert.Equal(1, native.CreateCount);
        Assert.Equal(0, native.OpenCount);
        Assert.Equal(1, native.SetConfigurationCount);
        Assert.Equal(1, native.UpCount);
        Assert.Equal(1, native.LoggingCount);
        Assert.Equal(1, addresses.ApplyCount);
        Assert.Equal(["10.8.0.2/32"], addresses.LastAddresses);

        var connected = await engine.GetStateAsync();
        Assert.Equal(VpnConnectionStatus.Connected, connected.Status);
        Assert.Equal(configuration.ServerEndpoint, connected.ServerEndpoint);

        await engine.DisconnectAsync();
        await engine.DisconnectAsync();

        Assert.False(engine.IsRunning);
        Assert.Equal(1, native.DownCount);
        Assert.Equal(1, native.CloseCount);

        var disconnected = await engine.GetStateAsync();
        Assert.Equal(VpnConnectionStatus.Disconnected, disconnected.Status);
    }

    [Fact]
    public async Task OpensExistingAdapterWhenCreateReportsAlreadyExists()
    {
        var native = new FakeNativeApi
        {
            CreateFailure = new NativeOperationException(
                nameof(WireGuardApi.WireGuardCreateAdapter),
                183,
                NativeDependencyPaths.WireGuardFileName)
        };
        var engine = new WireGuardTunnelEngine(
            native,
            new FakeAdapterAddressConfigurator(),
            new FakeAdapterIdentityResolver());

        await engine.ConnectAsync(
            WireGuardConfigParser.Parse(
                TestWireGuardConfig.RealisticClientConfig));

        Assert.Equal(1, native.CreateCount);
        Assert.Equal(1, native.OpenCount);
        Assert.True(engine.IsRunning);
    }

    [Fact]
    public async Task FailedConfigurationClosesAdapterAndReportsFaulted()
    {
        var native = new FakeNativeApi
        {
            ConfigurationFailure = new NativeOperationException(
                nameof(WireGuardApi.WireGuardSetConfiguration),
                87,
                NativeDependencyPaths.WireGuardFileName)
        };
        var engine = new WireGuardTunnelEngine(
            native,
            new FakeAdapterAddressConfigurator(),
            new FakeAdapterIdentityResolver());

        var exception = await Assert.ThrowsAsync<NativeOperationException>(
            () => engine.ConnectAsync(
                WireGuardConfigParser.Parse(
                    TestWireGuardConfig.RealisticClientConfig)));

        Assert.Equal(87, exception.Win32Error);
        Assert.Equal(nameof(WireGuardApi.WireGuardSetConfiguration),
            exception.Operation);
        Assert.Equal(1, native.DownCount);
        Assert.Equal(1, native.CloseCount);

        var state = await engine.GetStateAsync();
        Assert.Equal(VpnConnectionStatus.Faulted, state.Status);
    }

    [Fact]
    public async Task AddressConfigurationRunsAfterUpAndBeforeConnected()
    {
        var sequence = new List<string>();
        var native = new FakeNativeApi(sequence);
        var addresses = new FakeAdapterAddressConfigurator(sequence);
        var engine = new WireGuardTunnelEngine(
            native,
            addresses,
            new FakeAdapterIdentityResolver());
        engine.StateChanged += state =>
        {
            if (state.Status == VpnConnectionStatus.Connected)
            {
                sequence.Add("State:Connected");
            }
        };

        await engine.ConnectAsync(
            WireGuardConfigParser.Parse(
                TestWireGuardConfig.RealisticClientConfig));

        var upIndex = sequence.IndexOf("Up");
        var applyIndex = sequence.IndexOf("ApplyAddresses");
        var connectedIndex = sequence.IndexOf("State:Connected");

        Assert.True(upIndex >= 0);
        Assert.True(applyIndex > upIndex);
        Assert.True(connectedIndex > applyIndex);
        Assert.Equal("WGNest", addresses.LastAdapterName);
        Assert.Equal(["10.8.0.2/32"], addresses.LastAddresses);
    }

    [Fact]
    public async Task AddressConfigurationFailureRollsBackAndReturnsTypedError()
    {
        var sequence = new List<string>();
        var native = new FakeNativeApi(sequence);
        var failure = new AdapterAddressConfigurationException(
            "netsh interface ipv4 set address",
            "WGNest",
            "10.8.0.2/32",
            5,
            "Access is denied.");
        var addresses = new FakeAdapterAddressConfigurator(sequence)
        {
            Failure = failure
        };
        var engine = new WireGuardTunnelEngine(
            native,
            addresses,
            new FakeAdapterIdentityResolver());
        engine.StateChanged += state =>
        {
            if (state.Status == VpnConnectionStatus.Connected)
            {
                sequence.Add("State:Connected");
            }
        };

        var thrown = await Assert.ThrowsAsync<AdapterAddressConfigurationException>(
            () => engine.ConnectAsync(
                WireGuardConfigParser.Parse(
                    TestWireGuardConfig.RealisticClientConfig)));

        Assert.Same(failure, thrown);
        Assert.Contains("ApplyAddresses", sequence);
        Assert.Contains("Down", sequence);
        Assert.Contains("Close", sequence);
        Assert.True(sequence.IndexOf("ApplyAddresses") < sequence.IndexOf("Down"));
        Assert.True(sequence.IndexOf("Down") < sequence.IndexOf("Close"));
        Assert.DoesNotContain("State:Connected", sequence);
        Assert.False(engine.IsRunning);

        var state = await engine.GetStateAsync();
        Assert.Equal(VpnConnectionStatus.Faulted, state.Status);
    }

    [Fact]
    public async Task AdapterIdentityIsExposedWhileConnectedAndClearedAfterDisconnect()
    {
        var engine = new WireGuardTunnelEngine(
            new FakeNativeApi(),
            new FakeAdapterAddressConfigurator(),
            new FakeAdapterIdentityResolver());

        await engine.ConnectAsync(
            WireGuardConfigParser.Parse(
                TestWireGuardConfig.RealisticClientConfig));

        Assert.Equal(0x0000_0001_0000_0002UL, engine.AdapterLuid);
        Assert.Equal(12U, engine.AdapterIndex);

        await engine.DisconnectAsync();

        Assert.Equal(0UL, engine.AdapterLuid);
        Assert.Equal(0U, engine.AdapterIndex);
    }

    [Fact]
    public async Task AdapterIdentityFailureClosesAdapterAndFaults()
    {
        var native = new FakeNativeApi();
        var engine = new WireGuardTunnelEngine(
            native,
            new FakeAdapterAddressConfigurator(),
            new FakeAdapterIdentityResolver
            {
                Failure = new InvalidOperationException("alias not found")
            });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => engine.ConnectAsync(
                WireGuardConfigParser.Parse(
                    TestWireGuardConfig.RealisticClientConfig)));

        Assert.Equal(1, native.DownCount);
        Assert.Equal(1, native.CloseCount);
        Assert.Equal(0UL, engine.AdapterLuid);
        Assert.Equal(0U, engine.AdapterIndex);

        var state = await engine.GetStateAsync();
        Assert.Equal(VpnConnectionStatus.Faulted, state.Status);
    }

    private sealed class FakeNativeApi : IWireGuardNativeApi
    {
        private readonly WireGuardAdapterHandle _adapter =
            new((nint)0x1234);
        private readonly List<string>? _sequence;

        public FakeNativeApi(List<string>? sequence = null)
        {
            _sequence = sequence;
        }

        public int EnsureDependencyCount { get; private set; }

        public int CreateCount { get; private set; }

        public int OpenCount { get; private set; }

        public int SetConfigurationCount { get; private set; }

        public int LoggingCount { get; private set; }

        public int UpCount { get; private set; }

        public int DownCount { get; private set; }

        public int CloseCount { get; private set; }

        public NativeOperationException? CreateFailure { get; init; }

        public NativeOperationException? ConfigurationFailure { get; init; }

        private WireGuardAdapterState State { get; set; } =
            WireGuardAdapterState.Down;

        public void EnsureNativeDependencies()
        {
            EnsureDependencyCount++;
            _sequence?.Add("EnsureNativeDependencies");
        }

        public WireGuardAdapterHandle CreateAdapter(
            string name,
            Guid? requestedGuid)
        {
            CreateCount++;
            _sequence?.Add("Create");
            if (CreateFailure is not null)
            {
                throw CreateFailure;
            }

            return _adapter;
        }

        public WireGuardAdapterHandle OpenAdapter(string name)
        {
            OpenCount++;
            _sequence?.Add("Open");
            return _adapter;
        }

        public void CloseAdapter(WireGuardAdapterHandle adapter)
        {
            CloseCount++;
            _sequence?.Add("Close");
        }

        public void SetConfiguration(
            WireGuardAdapterHandle adapter,
            WireGuardNativeConfiguration configuration)
        {
            _sequence?.Add("SetConfiguration");
            if (ConfigurationFailure is not null)
            {
                throw ConfigurationFailure;
            }

            SetConfigurationCount++;
        }

        public void SetAdapterState(
            WireGuardAdapterHandle adapter,
            WireGuardAdapterState state)
        {
            State = state;
            _sequence?.Add(state == WireGuardAdapterState.Up ? "Up" : "Down");
            if (state == WireGuardAdapterState.Up)
            {
                UpCount++;
            }
            else
            {
                DownCount++;
            }
        }

        public WireGuardAdapterState GetAdapterState(
            WireGuardAdapterHandle adapter)
        {
            _sequence?.Add("GetAdapterState");
            return State;
        }

        public void SetAdapterLogging(
            WireGuardAdapterHandle adapter,
            WireGuardAdapterLogState logState)
        {
            LoggingCount++;
            _sequence?.Add("SetAdapterLogging");
        }
    }

    private sealed class FakeAdapterAddressConfigurator
        : IAdapterAddressConfigurator
    {
        private readonly List<string>? _sequence;

        public FakeAdapterAddressConfigurator(List<string>? sequence = null)
        {
            _sequence = sequence;
        }

        public int ApplyCount { get; private set; }

        public string? LastAdapterName { get; private set; }

        public IReadOnlyList<string> LastAddresses { get; private set; } = [];

        public Exception? Failure { get; init; }

        public Task ApplyAsync(
            string adapterName,
            IReadOnlyList<string> addresses,
            CancellationToken cancellationToken = default)
        {
            ApplyCount++;
            LastAdapterName = adapterName;
            LastAddresses = addresses.ToArray();
            _sequence?.Add("ApplyAddresses");

            return Failure is null
                ? Task.CompletedTask
                : Task.FromException(Failure);
        }
    }

    private sealed class FakeAdapterIdentityResolver
        : IAdapterIdentityResolver
    {
        public Exception? Failure { get; init; }

        public (ulong Luid, uint Index) Resolve(string adapterAlias)
            => Failure is null
                ? (0x0000_0001_0000_0002UL, 12U)
                : throw Failure;
    }
}
