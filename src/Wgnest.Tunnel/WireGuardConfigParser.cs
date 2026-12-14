namespace Wgnest.Tunnel;

public static class WireGuardConfigParser
{
    public static TunnelConfiguration ParseFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Parse(File.ReadAllText(path));
    }

    public static TunnelConfiguration Parse(string clientConfigText)
    {
        ArgumentNullException.ThrowIfNull(clientConfigText);

        var sections = ReadSections(clientConfigText);
        if (!sections.TryGetValue("Interface", out var interfaceSection))
        {
            throw new WireGuardConfigurationException(
                "WireGuard config is missing the [Interface] section.");
        }

        if (!sections.TryGetValue("Peer", out var peerSection))
        {
            throw new WireGuardConfigurationException(
                "WireGuard config is missing the [Peer] section.");
        }

        var privateKey = Require(interfaceSection, "PrivateKey", "Interface");
        _ = WireGuardKeyCodec.Decode(privateKey, "PrivateKey");

        var addressText = Require(interfaceSection, "Address", "Interface");
        var addresses = SplitList(addressText);
        if (addresses.Length == 0)
        {
            throw new WireGuardConfigurationException(
                "Interface Address must contain at least one CIDR.",
                "Address");
        }

        foreach (var address in addresses)
        {
            _ = WireGuardAllowedIpParser.Parse(address, "Address");
        }

        var dnsServers = interfaceSection.TryGetValue("DNS", out var dnsText)
            ? SplitList(dnsText)
            : [];

        var publicKey = Require(peerSection, "PublicKey", "Peer");
        _ = WireGuardKeyCodec.Decode(publicKey, "PublicKey");

        var endpoint = Require(peerSection, "Endpoint", "Peer");
        _ = WireGuardEndpointParser.Parse(endpoint);

        var allowedIpText = Require(peerSection, "AllowedIPs", "AllowedIPs");
        var allowedIPs = SplitList(allowedIpText);
        if (allowedIPs.Length == 0)
        {
            throw new WireGuardConfigurationException(
                "Peer AllowedIPs must contain at least one CIDR.",
                "AllowedIPs");
        }

        foreach (var allowedIp in allowedIPs)
        {
            _ = WireGuardAllowedIpParser.Parse(allowedIp, "AllowedIPs");
        }

        string? presharedKey = null;
        if (peerSection.TryGetValue("PresharedKey", out var presharedText) &&
            !string.IsNullOrWhiteSpace(presharedText))
        {
            presharedKey = presharedText;
            _ = WireGuardKeyCodec.Decode(presharedKey, "PresharedKey");
        }

        var keepalive = ParseKeepalive(peerSection);

        return new TunnelConfiguration
        {
            ServerEndpoint = endpoint,
            ServerPublicKey = publicKey,
            AssignedAddress = addresses[0],
            DnsServer = dnsServers.FirstOrDefault() ?? "",
            PrivateKey = privateKey,
            PresharedKey = presharedKey,
            Addresses = addresses,
            DnsServers = dnsServers,
            AllowedIPs = allowedIPs,
            PersistentKeepalive = keepalive
        };
    }

    private static Dictionary<string, Dictionary<string, string>> ReadSections(
        string text)
    {
        var sections = new Dictionary<string, Dictionary<string, string>>(
            StringComparer.OrdinalIgnoreCase);
        var sectionHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string>? currentSection = null;
        var currentSectionName = "";

        using var reader = new StringReader(text);
        var lineNumber = 0;
        while (reader.ReadLine() is { } line)
        {
            lineNumber++;
            var trimmed = line.Trim();
            if (trimmed.Length == 0 ||
                trimmed.StartsWith('#') ||
                trimmed.StartsWith(';'))
            {
                continue;
            }

            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                currentSectionName = trimmed[1..^1].Trim();
                if (currentSectionName.Length == 0)
                {
                    throw new WireGuardConfigurationException(
                        $"Empty section name at line {lineNumber}.");
                }

                if (!sectionHeaders.Add(currentSectionName))
                {
                    throw new WireGuardConfigurationException(
                        $"Duplicate [{currentSectionName}] section at " +
                        $"line {lineNumber}.");
                }

                currentSection = new Dictionary<string, string>(
                    StringComparer.OrdinalIgnoreCase);
                sections.Add(currentSectionName, currentSection);
                continue;
            }

            if (currentSection is null)
            {
                throw new WireGuardConfigurationException(
                    $"Key/value found before any section at line {lineNumber}.");
            }

            var separator = trimmed.IndexOf('=');
            if (separator <= 0)
            {
                throw new WireGuardConfigurationException(
                    $"Invalid key/value line {lineNumber}.");
            }

            var key = trimmed[..separator].Trim();
            var value = trimmed[(separator + 1)..].Trim();
            if (key.Length == 0)
            {
                throw new WireGuardConfigurationException(
                    $"Empty key at line {lineNumber}.");
            }

            if (!currentSection.TryAdd(key, value))
            {
                throw new WireGuardConfigurationException(
                    $"Duplicate key '{key}' in [{currentSectionName}] " +
                    $"at line {lineNumber}.",
                    key);
            }
        }

        return sections;
    }

    private static string Require(
        IReadOnlyDictionary<string, string> section,
        string key,
        string sectionName)
    {
        if (!section.TryGetValue(key, out var value) ||
            string.IsNullOrWhiteSpace(value))
        {
            throw new WireGuardConfigurationException(
                $"[{sectionName}] {key} is required.",
                key);
        }

        return value;
    }

    private static string[] SplitList(string value)
        => value.Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries |
            StringSplitOptions.TrimEntries);

    private static ushort ParseKeepalive(
        IReadOnlyDictionary<string, string> peerSection)
    {
        if (!peerSection.TryGetValue("PersistentKeepalive", out var text) ||
            string.IsNullOrWhiteSpace(text) ||
            string.Equals(text.Trim(), "off", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        if (!ushort.TryParse(text.Trim(), out var keepalive))
        {
            throw new WireGuardConfigurationException(
                "PersistentKeepalive must be an integer between 0 and 65535.",
                "PersistentKeepalive");
        }

        return keepalive;
    }
}
