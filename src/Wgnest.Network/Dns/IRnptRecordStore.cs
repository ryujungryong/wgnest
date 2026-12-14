namespace Wgnest.Network.Dns;

internal interface IRnptRecordStore
{
    IReadOnlyList<NrptRuleRecord> Load();

    void Save(IReadOnlyList<NrptRuleRecord> records);
}
