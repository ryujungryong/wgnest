using System.Net;

namespace Wgnest.Network;

/// <summary>
/// Describes the NRPT catch-all rule and the optional endpoint-hostname exemption.
/// </summary>
public sealed record DnsConfiguration(
    IReadOnlyList<IPAddress> Servers,
    string? EndpointHostName = null,
    string Namespace = ".")
{
    public void Validate()
    {
        if (Servers is null || Servers.Count == 0)
        {
            throw new ArgumentException(
                "At least one VPN DNS server is required; connecting without NRPT is not permitted.",
                nameof(Servers));
        }

        if (Servers.Any(server => server is null))
        {
            throw new ArgumentException(
                "The VPN DNS server list cannot contain null entries.",
                nameof(Servers));
        }

        if (string.IsNullOrWhiteSpace(Namespace))
        {
            throw new ArgumentException(
                "The NRPT namespace cannot be empty.",
                nameof(Namespace));
        }
    }
}
