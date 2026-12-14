using Wgnest.Contracts;

namespace Wgnest.App.ViewModels;

public sealed class VpnProfile
{
    public VpnProfile(string name, ConnectRequest request)
    {
        Name = name;
        Request = request;
    }

    public string Name { get; }

    public ConnectRequest Request { get; }

    public string Summary
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Request.ServerEndpoint))
            {
                return "No server endpoint configured.";
            }

            return string.IsNullOrWhiteSpace(Request.AssignedAddress)
                ? Request.ServerEndpoint
                : $"{Request.ServerEndpoint} ({Request.AssignedAddress})";
        }
    }

    public ConnectRequest CreateConnectRequest()
        => new()
        {
            ServerEndpoint = Request.ServerEndpoint,
            ServerPublicKey = Request.ServerPublicKey,
            AssignedAddress = Request.AssignedAddress,
            DnsServer = Request.DnsServer
        };

    public override string ToString() => Name;
}
