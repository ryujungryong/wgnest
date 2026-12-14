using Wgnest.Network.Routing;
using Xunit;

namespace Wgnest.Network.Tests;

public sealed class RouteManagerTests
{
    [Fact]
    public async Task ApplyPersistsPendingBeforeCreateAndConfirmsAfter()
    {
        var log = new List<string>();
        var store = new FakeRouteRecordStore(log);
        var table = new FakeRouteTableApi(log);
        var manager = new RouteManager(table, store);

        await manager.ApplyAsync(TestData.RouteConfiguration());

        Assert.Equal(
            [
                "store.load",
                "store.save:",
                "store.save:pending:203.0.113.10/32",
                "api.create:203.0.113.10/32",
                "store.save:created:203.0.113.10/32",
                "store.save:created:203.0.113.10/32,pending:0.0.0.0/1",
                "api.create:0.0.0.0/1",
                "store.save:created:203.0.113.10/32,created:0.0.0.0/1",
                "store.save:created:203.0.113.10/32,created:0.0.0.0/1,pending:128.0.0.0/1",
                "api.create:128.0.0.0/1",
                "store.save:created:203.0.113.10/32,created:0.0.0.0/1,created:128.0.0.0/1"
            ],
            log);
        Assert.Equal(
            ["203.0.113.10/32", "0.0.0.0/1", "128.0.0.0/1"],
            table.Created.Select(Describe));
        Assert.All(store.Records, record => Assert.Equal(RouteRecordState.Created, record.State));
    }

    [Fact]
    public async Task ApplyRecoversStaleCreatedRecordBeforeInstalling()
    {
        var log = new List<string>();
        var stale = TestData.Entry("0.0.0.0", 1, metric: 77);
        var store = new FakeRouteRecordStore(log)
        {
            Records = [new RouteRecord(stale, RouteRecordState.Created)]
        };
        var table = new FakeRouteTableApi(log);
        table.Live[table.Key(stale)] = stale;
        var manager = new RouteManager(table, store);

        await manager.ApplyAsync(TestData.RouteConfiguration());

        Assert.Equal(
            [
                "store.load",
                "api.get:0.0.0.0/1",
                "api.delete:0.0.0.0/1",
                "store.save:",
                "store.save:pending:203.0.113.10/32",
                "api.create:203.0.113.10/32",
                "store.save:created:203.0.113.10/32",
                "store.save:created:203.0.113.10/32,pending:0.0.0.0/1",
                "api.create:0.0.0.0/1",
                "store.save:created:203.0.113.10/32,created:0.0.0.0/1",
                "store.save:created:203.0.113.10/32,created:0.0.0.0/1,pending:128.0.0.0/1",
                "api.create:128.0.0.0/1",
                "store.save:created:203.0.113.10/32,created:0.0.0.0/1,created:128.0.0.0/1"
            ],
            log);
    }

    [Fact]
    public async Task PendingRecordWithLiveRouteIsNeverDeleted()
    {
        var log = new List<string>();
        var entry = TestData.Entry();
        var store = new FakeRouteRecordStore(log)
        {
            Records = [new RouteRecord(entry, RouteRecordState.Pending)]
        };
        var table = new FakeRouteTableApi(log);
        table.Live[table.Key(entry)] = entry;
        var manager = new RouteManager(table, store);

        var failure = await Assert.ThrowsAsync<RouteReclaimException>(
            () => manager.ReclaimAsync());

        Assert.Equal(
            [
                "store.load",
                "api.get:0.0.0.0/1",
                "store.save:pending:0.0.0.0/1"
            ],
            log);
        Assert.Empty(table.Deleted);
        Assert.Single(failure.Survivors);
        Assert.Single(store.Records);
        Assert.Equal(RouteRecordState.Pending, store.Records[0].State);
    }

    [Fact]
    public async Task PendingRecordWithNoLiveRouteIsCleared()
    {
        var log = new List<string>();
        var entry = TestData.Entry();
        var store = new FakeRouteRecordStore(log)
        {
            Records = [new RouteRecord(entry, RouteRecordState.Pending)]
        };
        var table = new FakeRouteTableApi(log);
        var manager = new RouteManager(table, store);

        await manager.ReclaimAsync();

        Assert.Equal(
            [
                "store.load",
                "api.get:0.0.0.0/1",
                "store.save:"
            ],
            log);
        Assert.Empty(table.Deleted);
        Assert.Empty(store.Records);
    }

    [Fact]
    public async Task ReclaimRetriesOnceThenSucceeds()
    {
        var log = new List<string>();
        var entry = TestData.Entry();
        var store = new FakeRouteRecordStore(log)
        {
            Records = [new RouteRecord(entry, RouteRecordState.Created)]
        };
        var table = new FakeRouteTableApi(log);
        table.Live[table.Key(entry)] = entry;
        table.DeleteResults.Enqueue(5);
        table.DeleteResults.Enqueue(0);
        var manager = new RouteManager(table, store);

        await manager.ReclaimAsync();

        Assert.Equal(
            [
                "store.load",
                "api.get:0.0.0.0/1",
                "api.delete:0.0.0.0/1",
                "api.delete:0.0.0.0/1",
                "store.save:"
            ],
            log);
        Assert.Empty(store.Records);
    }

    [Fact]
    public async Task ReclaimSurfacesSurvivorsAfterRetry()
    {
        var log = new List<string>();
        var entry = TestData.Entry();
        var store = new FakeRouteRecordStore(log)
        {
            Records = [new RouteRecord(entry, RouteRecordState.Created)]
        };
        var table = new FakeRouteTableApi(log);
        table.Live[table.Key(entry)] = entry;
        table.DeleteResults.Enqueue(5);
        table.DeleteResults.Enqueue(5);
        var manager = new RouteManager(table, store);

        var failure = await Assert.ThrowsAsync<RouteReclaimException>(
            () => manager.ReclaimAsync());

        Assert.Equal(
            [
                "store.load",
                "api.get:0.0.0.0/1",
                "api.delete:0.0.0.0/1",
                "api.delete:0.0.0.0/1",
                "store.save:created:0.0.0.0/1"
            ],
            log);
        Assert.Single(failure.Survivors);
        Assert.Equal(entry, failure.Survivors[0]);
        Assert.Single(store.Records);
        Assert.Equal(RouteRecordState.Created, store.Records[0].State);
    }

    [Fact]
    public async Task ReclaimNeverDeletesAChangedTuple()
    {
        var log = new List<string>();
        var recorded = TestData.Entry(metric: 10);
        var live = TestData.Entry(metric: 20);
        var store = new FakeRouteRecordStore(log)
        {
            Records = [new RouteRecord(recorded, RouteRecordState.Created)]
        };
        var table = new FakeRouteTableApi(log);
        table.Live[table.Key(recorded)] = live;
        var manager = new RouteManager(table, store);

        var failure = await Assert.ThrowsAsync<RouteReclaimException>(
            () => manager.ReclaimAsync());

        Assert.Equal(
            [
                "store.load",
                "api.get:0.0.0.0/1",
                "store.save:created:0.0.0.0/1"
            ],
            log);
        Assert.Single(failure.Survivors);
        Assert.Empty(table.Deleted);
        Assert.Equal(live, table.Live[table.Key(recorded)]);
    }

    [Fact]
    public async Task ApplyDoesNotClaimAnExistingRouteAndRollsBackEarlierInstalls()
    {
        var log = new List<string>();
        var desired = TestData.Entry("0.0.0.0", 1);
        var other = TestData.Entry("0.0.0.0", 1, metric: 99);
        var store = new FakeRouteRecordStore(log);
        var table = new FakeRouteTableApi(log);
        table.Live[table.Key(desired)] = other;
        table.AlreadyExists = true;
        var manager = new RouteManager(table, store);

        var failure = await Assert.ThrowsAsync<RouteInstallException>(
            () => manager.ApplyAsync(TestData.RouteConfiguration()));

        Assert.Empty(failure.Survivors);
        Assert.Equal(other, table.Live[table.Key(desired)]);
        Assert.DoesNotContain(
            table.Deleted,
            entry => entry.Destination.ToString() == "0.0.0.0" && entry.PrefixLength == 1);
        Assert.Contains(
            table.Deleted,
            entry => entry.Destination.ToString() == "203.0.113.10" && entry.PrefixLength == 32);
    }

    [Fact]
    public async Task ReclaimPersistsSurvivorsInInstallOrderSoEndpointIsRemovedLast()
    {
        var log = new List<string>();
        var store = new FakeRouteRecordStore(log);
        var table = new FakeRouteTableApi(log);
        var manager = new RouteManager(table, store);

        // Install all three routes, then fail every delete so all three survive.
        await manager.ApplyAsync(TestData.RouteConfiguration());

        foreach (var entry in store.Records.Select(record => record.Entry).ToList())
        {
            table.Live[table.Key(entry)] = entry;
            table.DeleteResults.Enqueue(5);
            table.DeleteResults.Enqueue(5);
        }

        var failure = await Assert.ThrowsAsync<RouteReclaimException>(
            () => manager.ReclaimAsync());

        Assert.Equal(3, failure.Survivors.Count);

        // The persisted record must list the endpoint /32 first, because
        // reclamation walks it in reverse and the endpoint has to go last.
        Assert.Equal(
            ["203.0.113.10/32", "0.0.0.0/1", "128.0.0.0/1"],
            store.Records.Select(record => Describe(record.Entry)));
    }

    [Fact]
    public async Task RollbackDeletesInReverseInstallOrder()
    {
        var log = new List<string>();
        var store = new FakeRouteRecordStore(log);
        var table = new FakeRouteTableApi(log)
        {
            CreateOverride = entry => entry.Destination.ToString() == "128.0.0.0" ? 5u : 0u
        };
        var manager = new RouteManager(table, store);

        await Assert.ThrowsAsync<RouteInstallException>(
            () => manager.ApplyAsync(TestData.RouteConfiguration()));

        Assert.Equal(
            ["0.0.0.0/1", "203.0.113.10/32"],
            table.Deleted.Select(Describe));
        Assert.Empty(store.Records);
    }

    private static string Describe(RouteEntry entry)
        => $"{entry.Destination}/{entry.PrefixLength}";

    private sealed class FakeRouteRecordStore : IRouteRecordStore
    {
        private readonly List<string> _log;

        public FakeRouteRecordStore(List<string> log)
        {
            _log = log;
        }

        public List<RouteRecord> Records { get; set; } = [];

        public IReadOnlyList<RouteRecord> Load()
        {
            _log.Add("store.load");
            return Records.ToList();
        }

        public void Save(IReadOnlyList<RouteRecord> records)
        {
            _log.Add(
                "store.save:" +
                string.Join(
                    ',',
                    records.Select(record =>
                        $"{record.State.ToString().ToLowerInvariant()}:{Describe(record.Entry)}")));
            Records = records.ToList();
        }
    }

    private sealed class FakeRouteTableApi : IRouteTableApi
    {
        private readonly List<string> _log;

        public FakeRouteTableApi(List<string> log)
        {
            _log = log;
        }

        public Dictionary<(string Destination, int Prefix, ulong Luid), RouteEntry> Live { get; } = [];

        public List<RouteEntry> Created { get; } = [];

        public List<RouteEntry> Deleted { get; } = [];

        public Queue<uint> DeleteResults { get; } = new();

        public bool AlreadyExists { get; set; }

        public Func<RouteEntry, uint>? CreateOverride { get; set; }

        public (string Destination, int Prefix, ulong Luid) Key(RouteEntry entry)
            => (entry.Destination.ToString(), entry.PrefixLength, entry.InterfaceLuid);

        public bool TryGet(RouteEntry entry, out RouteEntry? liveEntry)
        {
            _log.Add($"api.get:{Describe(entry)}");
            if (Live.TryGetValue(Key(entry), out var live))
            {
                liveEntry = live;
                return true;
            }

            liveEntry = null;
            return false;
        }

        public uint Create(RouteEntry entry)
        {
            _log.Add($"api.create:{Describe(entry)}");

            var result = CreateOverride?.Invoke(entry)
                ?? (AlreadyExists && Live.ContainsKey(Key(entry))
                    ? IpHelperRouteTableApi.ErrorObjectAlreadyExists
                    : 0u);

            if (result == 0)
            {
                Live[Key(entry)] = entry;
                Created.Add(entry);
            }

            return result;
        }

        public uint Delete(RouteEntry entry)
        {
            _log.Add($"api.delete:{Describe(entry)}");
            Deleted.Add(entry);

            var result = DeleteResults.Count == 0 ? 0u : DeleteResults.Dequeue();
            if (result is 0 or IpHelperRouteTableApi.ErrorNotFound)
            {
                Live.Remove(Key(entry));
            }

            return result;
        }
    }
}
