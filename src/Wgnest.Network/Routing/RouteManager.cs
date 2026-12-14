using System.ComponentModel;

namespace Wgnest.Network.Routing;

public sealed class RouteManager : IRouteManager
{
    private readonly IRouteTableApi _routeTable;
    private readonly IRouteRecordStore _recordStore;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public RouteManager()
        : this(new IpHelperRouteTableApi(), new RegistryRouteRecordStore())
    {
    }

    internal RouteManager(IRouteTableApi routeTable, IRouteRecordStore recordStore)
    {
        _routeTable = routeTable;
        _recordStore = recordStore;
    }

    public async Task ApplyAsync(
        RouteConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        configuration.Validate();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // A process killed during the previous connection leaves records behind.
            // Reclaim them before adding anything; a survivor aborts this connect.
            await ReclaimRecordedAsync().ConfigureAwait(false);

            var entries = RoutePlanner.Build(configuration);
            var createdRecords = new List<RouteRecord>(entries.Count);
            var confirmedEntries = new HashSet<RouteEntry>();

            try
            {
                foreach (var entry in entries)
                {
                    // Persist first so a crash between this line and Create still
                    // leaves an inspectable record on the next start. Pending
                    // alone never authorizes deletion.
                    var pendingRecords = new List<RouteRecord>(createdRecords)
                    {
                        new(entry, RouteRecordState.Pending)
                    };
                    _recordStore.Save(pendingRecords);

                    var result = _routeTable.Create(entry);
                    if (result == IpHelperRouteTableApi.ErrorObjectAlreadyExists)
                    {
                        _recordStore.Save(createdRecords);
                        throw new RouteInstallException(
                            $"A route for {entry.Destination}/{entry.PrefixLength} already exists. " +
                            "Wgnest did not create it in this operation, so it refuses to claim or delete it.",
                            []);
                    }
                    else if (result != 0)
                    {
                        _recordStore.Save(createdRecords);
                        throw new RouteInstallException(
                            $"CreateIpForwardEntry2 failed for " +
                            $"{entry.Destination}/{entry.PrefixLength} " +
                            $"(LUID {entry.InterfaceLuid}, metric {entry.Metric}).",
                            [],
                            new Win32Exception(unchecked((int)result)));
                    }

                    // Create returned success. Promote the record to Created in
                    // the same critical section; a crash before this save leaves
                    // a Pending record that will only be inspected, not deleted.
                    confirmedEntries.Add(entry);
                    createdRecords.Add(new RouteRecord(entry, RouteRecordState.Created));
                    _recordStore.Save(createdRecords);
                }
            }
            catch (Exception applyFailure)
            {
                var survivors = await DeleteRecordedAsync(
                        _recordStore.Load(),
                        confirmedEntries)
                    .ConfigureAwait(false);
                _recordStore.Save(survivors);

                if (survivors.Count == 0)
                {
                    throw;
                }

                throw new RouteInstallException(
                    "Route installation failed and rollback could not remove every route.",
                    survivors.Select(record => record.Entry).ToArray(),
                    applyFailure);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ReclaimAsync(CancellationToken cancellationToken = default)
    {
        // Teardown is deliberately not cancellable: stopping halfway leaves
        // routes that can blackhole the host after the tunnel is gone.
        _ = cancellationToken;
        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            await ReclaimRecordedAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ReclaimRecordedAsync()
    {
        var recorded = _recordStore.Load();
        if (recorded.Count == 0)
        {
            _recordStore.Save([]);
            return;
        }

        var survivors = await DeleteRecordedAsync(recorded, confirmedInThisProcess: null)
            .ConfigureAwait(false);
        _recordStore.Save(survivors);

        if (survivors.Count > 0)
        {
            throw new RouteReclaimException(
                $"Route reclamation left {survivors.Count} recorded route(s) in place.",
                survivors.Select(record => record.Entry).ToArray());
        }
    }

    private async Task<IReadOnlyList<RouteRecord>> DeleteRecordedAsync(
        IReadOnlyList<RouteRecord> recorded,
        IReadOnlySet<RouteEntry>? confirmedInThisProcess)
    {
        var survivors = new List<RouteRecord>();

        // Rollback in reverse install order. The endpoint /32 is installed
        // first and therefore removed last, keeping the outer transport alive
        // while the tunnel routes disappear.
        for (var index = recorded.Count - 1; index >= 0; index--)
        {
            var record = recorded[index];
            var state = record.State;

            // A pending record can be safely treated as Created only when this
            // process has already observed a successful Create for that tuple.
            if (state == RouteRecordState.Pending &&
                confirmedInThisProcess?.Contains(record.Entry) == true)
            {
                state = RouteRecordState.Created;
            }

            RouteEntry? live;
            try
            {
                if (!_routeTable.TryGet(record.Entry, out live))
                {
                    continue;
                }
            }
            catch (Exception lookupFailure)
            {
                NetworkLog.Warning(
                    $"Could not inspect recorded route " +
                    $"{record.Entry.Destination}/{record.Entry.PrefixLength}: " +
                    lookupFailure.Message);
                survivors.Add(record with { State = state });
                continue;
            }

            if (state == RouteRecordState.Pending)
            {
                NetworkLog.Warning(
                    $"Recorded route {record.Entry.Destination}/{record.Entry.PrefixLength} " +
                    $"on LUID {record.Entry.InterfaceLuid} is pending and was never confirmed " +
                    "created; inspecting it but refusing to delete it.");
                survivors.Add(record with { State = RouteRecordState.Pending });
                continue;
            }

            if (live is null || !RouteEntryMatcher.Matches(record.Entry, live))
            {
                NetworkLog.Warning(
                    $"Recorded route {record.Entry.Destination}/{record.Entry.PrefixLength} " +
                    $"on LUID {record.Entry.InterfaceLuid} no longer matches the live tuple; " +
                    "leaving it in place instead of deleting a route Wgnest does not own.");
                survivors.Add(record with { State = RouteRecordState.Created });
                continue;
            }

            if (!await DeleteWithRetryAsync(record.Entry).ConfigureAwait(false))
            {
                survivors.Add(record with { State = RouteRecordState.Created });
            }
        }

        // Survivors were collected while walking install order in reverse, so
        // restore install order before persisting: the persisted record is read
        // back and reclaimed newest-first, and the endpoint /32 must stay last.
        survivors.Reverse();
        return survivors;
    }

    private async Task<bool> DeleteWithRetryAsync(RouteEntry entry)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            uint result;
            try
            {
                result = _routeTable.Delete(entry);
            }
            catch (Exception deleteFailure)
            {
                NetworkLog.Warning(
                    $"DeleteIpForwardEntry2 threw for {entry.Destination}/{entry.PrefixLength} " +
                    $"(attempt {attempt + 1}/2): {deleteFailure.Message}");
                result = uint.MaxValue;
            }

            if (result == 0 || result == IpHelperRouteTableApi.ErrorNotFound)
            {
                return true;
            }

            NetworkLog.Warning(
                $"DeleteIpForwardEntry2 failed for {entry.Destination}/{entry.PrefixLength} " +
                $"(attempt {attempt + 1}/2, Win32 {result}).");

            if (attempt == 0)
            {
                // Reclamation must finish even when the caller cancelled.
                await Task.Delay(TimeSpan.FromMilliseconds(100), CancellationToken.None)
                    .ConfigureAwait(false);
            }
        }

        return false;
    }
}
