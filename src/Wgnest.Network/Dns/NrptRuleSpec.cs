using System.Net;

namespace Wgnest.Network.Dns;

public sealed record NrptRuleSpec(
    string Namespace,
    IReadOnlyList<IPAddress> NameServers,
    string DisplayName,
    string Comment,
    bool IsExemption);
