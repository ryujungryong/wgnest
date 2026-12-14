using System.Net;

namespace Wgnest.Network.Dns;

public static class NrptRuleBuilder
{
    public static IReadOnlyList<NrptRuleSpec> Build(
        DnsConfiguration configuration,
        string marker)
    {
        configuration.Validate();

        if (string.IsNullOrWhiteSpace(marker))
        {
            throw new ArgumentException("The NRPT rule marker cannot be empty.", nameof(marker));
        }

        var servers = configuration.Servers
            .Distinct()
            .ToArray();
        var catchAllNamespace = NormalizeNamespace(configuration.Namespace);
        var comment = $"Wgnest NRPT rule {marker}";

        var rules = new List<NrptRuleSpec>
        {
            new(
                catchAllNamespace,
                servers,
                $"Wgnest {marker} catch-all",
                comment,
                IsExemption: false)
        };

        var endpointNamespace = NormalizeOptionalEndpoint(configuration.EndpointHostName);
        if (endpointNamespace is not null &&
            !string.Equals(endpointNamespace, catchAllNamespace, StringComparison.OrdinalIgnoreCase))
        {
            rules.Add(new NrptRuleSpec(
                endpointNamespace,
                Array.Empty<IPAddress>(),
                $"Wgnest {marker} endpoint-exempt",
                comment,
                IsExemption: true));
        }

        return rules;
    }

    internal static string NormalizeNamespace(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("An NRPT namespace cannot be empty.", nameof(value));
        }

        if (trimmed != ".")
        {
            trimmed = trimmed.TrimEnd('.');
            if (trimmed.Length == 0)
            {
                throw new ArgumentException("An NRPT namespace cannot be empty.", nameof(value));
            }
        }

        if (trimmed.Any(char.IsWhiteSpace))
        {
            throw new ArgumentException(
                $"The NRPT namespace '{value}' contains whitespace.",
                nameof(value));
        }

        return trimmed.ToLowerInvariant();
    }

    private static string? NormalizeOptionalEndpoint(string? hostName)
    {
        if (string.IsNullOrWhiteSpace(hostName))
        {
            return null;
        }

        var normalized = NormalizeNamespace(hostName);
        if (normalized == "." || IPAddress.TryParse(normalized, out _))
        {
            return null;
        }

        return normalized;
    }
}
