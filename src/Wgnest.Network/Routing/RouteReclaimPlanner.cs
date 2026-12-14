namespace Wgnest.Network.Routing;

public sealed record RouteReclaimPlan(
    IReadOnlyList<RouteEntry> Delete,
    IReadOnlyList<RouteEntry> Survivors,
    IReadOnlyList<RouteEntry> AlreadyGone);

public static class RouteReclaimPlanner
{
    /// <summary>
    /// Classifies recorded routes against the live table without mutating anything.
    /// A recorded route that is absent is already gone. A route with the same
    /// destination/LUID but a different tuple is not ours to delete and survives.
    /// </summary>
    public static RouteReclaimPlan Plan(
        IReadOnlyList<RouteEntry> recorded,
        IReadOnlyList<RouteEntry> live)
    {
        var delete = new List<RouteEntry>();
        var survivors = new List<RouteEntry>();
        var alreadyGone = new List<RouteEntry>();

        foreach (var record in recorded)
        {
            RouteEntry? candidate = null;
            foreach (var liveEntry in live)
            {
                if (liveEntry.Destination.Equals(record.Destination) &&
                    liveEntry.PrefixLength == record.PrefixLength &&
                    liveEntry.InterfaceLuid == record.InterfaceLuid)
                {
                    candidate = liveEntry;
                    break;
                }
            }

            if (candidate is null)
            {
                alreadyGone.Add(record);
            }
            else if (RouteEntryMatcher.Matches(record, candidate))
            {
                delete.Add(record);
            }
            else
            {
                survivors.Add(record);
            }
        }

        return new RouteReclaimPlan(delete, survivors, alreadyGone);
    }
}
