using System.Text.Json;

namespace Wgnest.Network.Dns;

internal sealed record NrptRuleRecord(
    string? Name,
    string Namespace,
    string DisplayName,
    string Comment,
    bool IsExemption)
{
    public bool IsPending => string.IsNullOrWhiteSpace(Name);

    public string Serialize() => JsonSerializer.Serialize(this);

    public static NrptRuleRecord Deserialize(string value)
    {
        var record = JsonSerializer.Deserialize<NrptRuleRecord>(value)
            ?? throw new InvalidDataException("The NRPT rule record is empty.");

        if (string.IsNullOrWhiteSpace(record.Namespace) ||
            string.IsNullOrWhiteSpace(record.DisplayName) ||
            string.IsNullOrWhiteSpace(record.Comment))
        {
            throw new InvalidDataException(
                "The NRPT rule record is missing its namespace, display name, or marker.");
        }

        return record;
    }
}
