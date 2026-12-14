using Microsoft.Win32;

namespace Wgnest.Network.Routing;

public static class RouteRegistryLayout
{
    public const string KeyPath = @"SOFTWARE\Wgnest\RoutingTable";
    public const string ValueName = "Entries";
    public const RegistryValueKind ValueKind = RegistryValueKind.MultiString;
}
