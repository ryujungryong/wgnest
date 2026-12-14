using System.Text.Json;
using Microsoft.Win32;

namespace Wgnest.Network.Dns;

internal sealed class RegistryNrptRecordStore : IRnptRecordStore
{
    public IReadOnlyList<NrptRuleRecord> Load()
    {
        using var key = Registry.LocalMachine.OpenSubKey(NrptRegistryLayout.KeyPath, writable: false);
        if (key is null)
        {
            return [];
        }

        var raw = key.GetValue(
            NrptRegistryLayout.ValueName,
            null,
            RegistryValueOptions.DoNotExpandEnvironmentNames);

        var lines = raw switch
        {
            null => Array.Empty<string>(),
            string single => [single],
            string[] multiple => multiple,
            _ => throw new InvalidDataException(
                $"Registry value {NrptRegistryLayout.KeyPath}\\{NrptRegistryLayout.ValueName} " +
                "is not a REG_MULTI_SZ value.")
        };

        var records = new List<NrptRuleRecord>(lines.Length);
        foreach (var line in lines)
        {
            if (string.IsNullOrEmpty(line))
            {
                continue;
            }

            try
            {
                records.Add(NrptRuleRecord.Deserialize(line));
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException(
                    $"Cannot parse the recorded NRPT rule '{line}' at " +
                    $"{NrptRegistryLayout.KeyPath}\\{NrptRegistryLayout.ValueName}.",
                    exception);
            }
        }

        return records;
    }

    public void Save(IReadOnlyList<NrptRuleRecord> records)
    {
        using var key = Registry.LocalMachine.CreateSubKey(
            NrptRegistryLayout.KeyPath,
            writable: true)
            ?? throw new InvalidOperationException(
                $"Cannot create {NrptRegistryLayout.KeyPath}.");

        if (records.Count == 0)
        {
            key.DeleteValue(NrptRegistryLayout.ValueName, throwOnMissingValue: false);
            return;
        }

        key.SetValue(
            NrptRegistryLayout.ValueName,
            records.Select(record => record.Serialize()).ToArray(),
            NrptRegistryLayout.ValueKind);
    }
}
