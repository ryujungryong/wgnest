namespace Wgnest.Network.Routing;

public static class RouteEntryMatcher
{
    /// <summary>
    /// A live route is ours only when every recorded tuple field matches.
    /// Interface index is deliberately excluded because it can change while the LUID does not.
    /// </summary>
    public static bool Matches(RouteEntry recorded, RouteEntry live)
        => recorded.Destination.Equals(live.Destination)
            && recorded.PrefixLength == live.PrefixLength
            && recorded.NextHop.Equals(live.NextHop)
            && recorded.InterfaceLuid == live.InterfaceLuid
            && recorded.Metric == live.Metric;
}
