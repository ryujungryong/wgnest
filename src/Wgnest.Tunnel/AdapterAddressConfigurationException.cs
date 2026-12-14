namespace Wgnest.Tunnel;

public sealed class AdapterAddressConfigurationException : Exception
{
    public AdapterAddressConfigurationException(
        string operation,
        string adapterName,
        string address,
        int errorCode,
        string? diagnostic = null,
        Exception? innerException = null)
        : base(CreateMessage(
            operation,
            adapterName,
            address,
            errorCode,
            diagnostic), innerException)
    {
        Operation = operation;
        AdapterName = adapterName;
        Address = address;
        ErrorCode = errorCode;
        Diagnostic = diagnostic;
    }

    public string Operation { get; }

    public string AdapterName { get; }

    public string Address { get; }

    public int ErrorCode { get; }

    public string? Diagnostic { get; }

    private static string CreateMessage(
        string operation,
        string adapterName,
        string address,
        int errorCode,
        string? diagnostic)
    {
        var message =
            $"{operation} failed for adapter '{adapterName}' and address " +
            $"'{address}' with code {errorCode}.";

        return string.IsNullOrWhiteSpace(diagnostic)
            ? message
            : $"{message} {diagnostic.Trim()}";
    }
}
