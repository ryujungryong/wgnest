using System.Runtime.Serialization;

namespace Wgnest.Contracts;

[DataContract]
public sealed class SetKillSwitchRequest
{
    [DataMember(Order = 1)]
    public bool Enabled { get; set; }
}
