namespace Wgnest.Contracts.Transport;

public sealed class IpcSettings
{
    public string PipePrefix { get; set; } = "";

    public string PipeNamespace { get; set; } = "";
}
