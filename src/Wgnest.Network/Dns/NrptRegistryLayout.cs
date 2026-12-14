using Microsoft.Win32;

namespace Wgnest.Network.Dns;

public static class NrptRegistryLayout
{
    public const string KeyPath = @"SOFTWARE\Wgnest\NrptRules";
    public const string ValueName = "Rules";
    public const RegistryValueKind ValueKind = RegistryValueKind.MultiString;
}
