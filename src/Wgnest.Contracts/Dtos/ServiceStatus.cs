using System.Runtime.Serialization;

namespace Wgnest.Contracts;

[DataContract]
public sealed class ServiceStatus
{
    [DataMember(Order = 1)]
    public bool ServiceRunning { get; set; }

    [DataMember(Order = 2)]
    public bool KillSwitchEnabled { get; set; }

    [DataMember(Order = 3)]
    public string Version { get; set; } = "";

    [DataMember(Order = 4)]
    public VpnState VpnState { get; set; } = new();
}
