namespace Wgnest.Tunnel;

public sealed class WireGuardConfigurationException : FormatException
{
    public WireGuardConfigurationException(string message, string? fieldName = null)
        : base(message)
    {
        FieldName = fieldName;
    }

    public WireGuardConfigurationException(
        string message,
        string? fieldName,
        Exception innerException)
        : base(message, innerException)
    {
        FieldName = fieldName;
    }

    public string? FieldName { get; }
}
