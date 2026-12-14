namespace Wgnest.Tunnel;

public readonly record struct WireGuardEndpoint(string Host, int Port)
{
    public static WireGuardEndpoint Parse(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new WireGuardConfigurationException(
                "Endpoint is required.",
                "Endpoint");
        }

        var text = value.Trim();
        string host;
        string portText;

        if (text.StartsWith('['))
        {
            var closingBracket = text.IndexOf(']');
            if (closingBracket < 0 ||
                closingBracket + 1 >= text.Length ||
                text[closingBracket + 1] != ':')
            {
                throw new WireGuardConfigurationException(
                    "Endpoint IPv6 addresses must use [address]:port syntax.",
                    "Endpoint");
            }

            host = text[1..closingBracket];
            portText = text[(closingBracket + 2)..];
        }
        else
        {
            var separator = text.LastIndexOf(':');
            if (separator <= 0)
            {
                throw new WireGuardConfigurationException(
                    "Endpoint must use host:port or [IPv6]:port syntax.",
                    "Endpoint");
            }

            host = text[..separator];
            portText = text[(separator + 1)..];

            if (host.Contains(':'))
            {
                throw new WireGuardConfigurationException(
                    "Endpoint IPv6 addresses must use [address]:port syntax.",
                    "Endpoint");
            }
        }

        if (string.IsNullOrWhiteSpace(host))
        {
            throw new WireGuardConfigurationException(
                "Endpoint host must not be empty.",
                "Endpoint");
        }

        if (!int.TryParse(portText, out var port) || port is < 1 or > 65535)
        {
            throw new WireGuardConfigurationException(
                "Endpoint port must be between 1 and 65535.",
                "Endpoint");
        }

        return new WireGuardEndpoint(host, port);
    }
}

public static class WireGuardEndpointParser
{
    public static WireGuardEndpoint Parse(string value)
        => WireGuardEndpoint.Parse(value);
}
