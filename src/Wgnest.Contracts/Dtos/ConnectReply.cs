using System.Runtime.Serialization;

namespace Wgnest.Contracts;

[DataContract]
public sealed class ConnectReply
{
    [DataMember(Order = 1)]
    public bool Accepted { get; set; }

    [DataMember(Order = 2)]
    public string Message { get; set; } = "";

    [DataMember(Order = 3)]
    public VpnState State { get; set; } = new();
}
