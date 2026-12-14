namespace Wgnest.Tunnel;

public sealed record TunnelConfiguration
{
    public const string DefaultAdapterName = "WGNest";

    public TunnelConfiguration()
    {
    }

    public TunnelConfiguration(
        string serverEndpoint,
        string serverPublicKey,
        string assignedAddress,
        string dnsServer)
    {
        ServerEndpoint = serverEndpoint;
        ServerPublicKey = serverPublicKey;
        AssignedAddress = assignedAddress;
        DnsServer = dnsServer;
        Addresses = string.IsNullOrWhiteSpace(assignedAddress)
            ? []
            : [assignedAddress];
        DnsServers = string.IsNullOrWhiteSpace(dnsServer)
            ? []
            : [dnsServer];
    }

    public string ServerEndpoint { get; init; } = "";

    public string ServerPublicKey { get; init; } = "";

    public string AssignedAddress { get; init; } = "";

    public string DnsServer { get; init; } = "";

    public string PrivateKey { get; init; } = "";

    public string? PresharedKey { get; init; }

    public IReadOnlyList<string> Addresses { get; init; } = [];

    public IReadOnlyList<string> DnsServers { get; init; } = [];

    public IReadOnlyList<string> AllowedIPs { get; init; } = ["0.0.0.0/0"];

    public ushort PersistentKeepalive { get; init; }

    public string AdapterName { get; init; } = DefaultAdapterName;

    public Guid? AdapterGuid { get; init; }

    public static TunnelConfiguration Parse(string clientConfigText)
        => WireGuardConfigParser.Parse(clientConfigText);

    public static TunnelConfiguration ParseFile(string path)
        => WireGuardConfigParser.ParseFile(path);
}
