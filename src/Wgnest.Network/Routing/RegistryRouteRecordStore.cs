using Microsoft.Win32;

namespace Wgnest.Network.Routing;

internal sealed class RegistryRouteRecordStore : IRouteRecordStore
{
    public IReadOnlyList<RouteRecord> Load()
    {
        using var key = Registry.LocalMachine.OpenSubKey(RouteRegistryLayout.KeyPath, writable: false);
        if (key is null)
        {
            return [];
        }

        var raw = key.GetValue(
            RouteRegistryLayout.ValueName,
            null,
            RegistryValueOptions.DoNotExpandEnvironmentNames);

        var lines = raw switch
        {
            null => Array.Empty<string>(),
            string single => [single],
            string[] multiple => multiple,
            _ => throw new InvalidDataException(
                $"Registry value {RouteRegistryLayout.KeyPath}\\{RouteRegistryLayout.ValueName} " +
                "is not a REG_MULTI_SZ value.")
        };

        var records = new List<RouteRecord>(lines.Length);
        foreach (var line in lines)
        {
            if (string.IsNullOrEmpty(line))
            {
                continue;
            }

            if (!RouteRecordCodec.TryParse(line, out var record) || record is null)
            {
                throw new InvalidDataException(
                    $"Cannot parse the recorded route '{line}' at " +
                    $"{RouteRegistryLayout.KeyPath}\\{RouteRegistryLayout.ValueName}. " +
                    "Refusing to continue with an unreclaimable route record.");
            }

            records.Add(record);
        }

        return records;
    }

    public void Save(IReadOnlyList<RouteRecord> records)
    {
        using var key = Registry.LocalMachine.CreateSubKey(
            RouteRegistryLayout.KeyPath,
            writable: true)
            ?? throw new InvalidOperationException(
                $"Cannot create {RouteRegistryLayout.KeyPath}.");

        if (records.Count == 0)
        {
            key.DeleteValue(RouteRegistryLayout.ValueName, throwOnMissingValue: false);
            return;
        }

        var lines = records
            .Select(RouteRecordCodec.Format)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        key.SetValue(
            RouteRegistryLayout.ValueName,
            lines,
            RouteRegistryLayout.ValueKind);
    }
}
