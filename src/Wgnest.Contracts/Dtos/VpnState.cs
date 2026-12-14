using System.Runtime.Serialization;

namespace Wgnest.Contracts;

[DataContract]
public enum VpnConnectionStatus
{
    [EnumMember]
    Disconnected = 0,

    [EnumMember]
    Connecting = 1,

    [EnumMember]
    Connected = 2,

    [EnumMember]
    Disconnecting = 3,

    [EnumMember]
    Faulted = 4
}

[DataContract]
public sealed class VpnState
{
    [DataMember(Order = 1)]
    public VpnConnectionStatus Status { get; set; }

    [DataMember(Order = 2)]
    public string ServerEndpoint { get; set; } = "";

    [DataMember(Order = 3)]
    public DateTime TimestampUtc { get; set; } = DateTime.UnixEpoch;

    [DataMember(Order = 4)]
    public string Message { get; set; } = "";
}
