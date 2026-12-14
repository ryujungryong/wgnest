using System.Net;
using ProtoBuf.Grpc;
using Wgnest.Contracts;
using Wgnest.Tunnel;
using Wgnest.Tunnel.Native;

namespace Wgnest.Service;

public sealed class VpnController : IVpnController
{
    private readonly ServiceProfileLoader _profiles;
    private readonly VpnSession _session;

    public VpnController(ServiceProfileLoader profiles, VpnSession session)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(session);
        _profiles = profiles;
        _session = session;
    }

    public async Task<ConnectReply> ConnectAsync(
        ConnectRequest request,
        CallContext context = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        TunnelConfiguration profile;
        try
        {
            profile = _profiles.Load();
        }
        catch (Exception exception)
        {
            return Rejected(
                $"Cannot load the WireGuard profile from '{_profiles.ProfilePath}': " +
                exception.Message);
        }

        if (!TryMatchProfile(request, profile, out var mismatch))
        {
            return Rejected(mismatch);
        }

        try
        {
            await _session.ConnectAsync(profile, context.CancellationToken)
                .ConfigureAwait(false);

            return new ConnectReply
            {
                Accepted = true,
                Message = $"Connected to {profile.ServerEndpoint}.",
                State = _session.CurrentState
            };
        }
        catch (Exception exception)
        {
            return new ConnectReply
            {
                Accepted = false,
                Message = $"Connect failed: {exception.Message}",
                State = _session.CurrentState
            };
        }
    }

    public Task DisconnectAsync(CallContext context = default)
        => _session.DisconnectAsync(context.CancellationToken);

    public async IAsyncEnumerable<VpnState> SubscribeStateAsync(
        CallContext context = default)
    {
        await foreach (var state in _session
                           .SubscribeStateAsync(context.CancellationToken)
                           .ConfigureAwait(false))
        {
            yield return state;
        }
    }

    private ConnectReply Rejected(string message)
        => new()
        {
            Accepted = false,
            Message = message,
            State = _session.CurrentState
        };

    private static bool TryMatchProfile(
        ConnectRequest request,
        TunnelConfiguration profile,
        out string message)
    {
        if (!string.IsNullOrWhiteSpace(request.ServerEndpoint))
        {
            WireGuardEndpoint requested;
            WireGuardEndpoint configured;
            try
            {
                requested = WireGuardEndpointParser.Parse(request.ServerEndpoint);
                configured = WireGuardEndpointParser.Parse(profile.ServerEndpoint);
            }
            catch (WireGuardConfigurationException exception)
            {
                message =
                    $"ServerEndpoint is invalid: {exception.Message}";
                return false;
            }

            if (requested.Port != configured.Port ||
                !string.Equals(
                    requested.Host,
                    configured.Host,
                    StringComparison.OrdinalIgnoreCase))
            {
                message =
                    $"ServerEndpoint '{request.ServerEndpoint}' does not match " +
                    $"the loaded profile endpoint '{profile.ServerEndpoint}'.";
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(request.ServerPublicKey))
        {
            byte[] requestedKey;
            byte[] configuredKey;
            try
            {
                requestedKey = WireGuardKeyCodec.Decode(
                    request.ServerPublicKey,
                    "ServerPublicKey");
                configuredKey = WireGuardKeyCodec.Decode(
                    profile.ServerPublicKey,
                    "ServerPublicKey");
            }
            catch (WireGuardConfigurationException exception)
            {
                message = $"ServerPublicKey is invalid: {exception.Message}";
                return false;
            }

            if (!requestedKey.AsSpan().SequenceEqual(configuredKey))
            {
                message =
                    "ServerPublicKey does not match the loaded profile.";
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(request.AssignedAddress) &&
            !ProfileContainsAddress(profile, request.AssignedAddress))
        {
            message =
                $"AssignedAddress '{request.AssignedAddress}' does not match " +
                "the loaded profile.";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(request.DnsServer) &&
            !ProfileContainsDnsServer(profile, request.DnsServer))
        {
            message =
                $"DnsServer '{request.DnsServer}' does not match the loaded profile.";
            return false;
        }

        message = "";
        return true;
    }

    private static bool ProfileContainsAddress(
        TunnelConfiguration profile,
        string requestedAddress)
    {
        WireGuardAllowedIp requested;
        try
        {
            requested = WireGuardAllowedIpParser.Parse(
                requestedAddress,
                "AssignedAddress");
        }
        catch (WireGuardConfigurationException)
        {
            return false;
        }

        foreach (var address in profile.Addresses)
        {
            try
            {
                var configured = WireGuardAllowedIpParser.Parse(
                    address,
                    "Address");
                if (SameAllowedIp(requested, configured))
                {
                    return true;
                }
            }
            catch (WireGuardConfigurationException)
            {
                return false;
            }
        }

        return false;
    }

    private static bool ProfileContainsDnsServer(
        TunnelConfiguration profile,
        string requestedDnsServer)
    {
        if (!IPAddress.TryParse(requestedDnsServer.Trim(), out var requested))
        {
            return false;
        }

        var configured = profile.DnsServers.Count > 0
            ? profile.DnsServers
            : string.IsNullOrWhiteSpace(profile.DnsServer)
                ? []
                : [profile.DnsServer];

        foreach (var value in configured)
        {
            if (IPAddress.TryParse(value, out var address) &&
                address.Equals(requested))
            {
                return true;
            }
        }

        return false;
    }

    private static bool SameAllowedIp(
        WireGuardAllowedIp left,
        WireGuardAllowedIp right)
        => left.AddressFamily == right.AddressFamily &&
           left.Cidr == right.Cidr &&
           WireGuardAllowedIpParser.GetAddressBytes(left)
               .AsSpan()
               .SequenceEqual(WireGuardAllowedIpParser.GetAddressBytes(right));
}
