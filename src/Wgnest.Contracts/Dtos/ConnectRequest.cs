using System.Runtime.Serialization;

namespace Wgnest.Contracts;

[DataContract]
public sealed class ConnectRequest
{
    [DataMember(Order = 1)]
    public string ServerEndpoint { get; set; } = "";

    [DataMember(Order = 2)]
    public string ServerPublicKey { get; set; } = "";

    [DataMember(Order = 3)]
    public string AssignedAddress { get; set; } = "";

    [DataMember(Order = 4)]
    public string DnsServer { get; set; } = "";

    // Private key material is intentionally absent from the IPC contract.
}
