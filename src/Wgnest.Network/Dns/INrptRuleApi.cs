namespace Wgnest.Network.Dns;

internal sealed record NrptLiveRule(
    string Name,
    string Namespace,
    IReadOnlyList<string> NameServers,
    string? DisplayName,
    string? Comment);

internal interface INrptRuleApi
{
    IReadOnlyList<NrptLiveRule> ListRules();

    string AddRule(NrptRuleSpec rule);

    void RemoveRule(string name);
}
