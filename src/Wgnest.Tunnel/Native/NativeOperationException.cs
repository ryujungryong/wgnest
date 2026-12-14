using System.ComponentModel;

namespace Wgnest.Tunnel.Native;

public sealed class NativeOperationException : Exception
{
    public NativeOperationException(
        string operation,
        int win32Error,
        string? library = null)
        : this(operation, win32Error, library, null, false)
    {
    }

    public NativeOperationException(
        string operation,
        int errorCode,
        string? library,
        Exception? innerException,
        bool isHResult)
        : base(CreateMessage(operation, errorCode, library, isHResult),
            innerException)
    {
        Operation = operation;
        Win32Error = errorCode;
        NativeLibrary = library;
        IsHResult = isHResult;
    }

    public string Operation { get; }

    public int ErrorCode => Win32Error;

    public int Win32Error { get; }

    public string? NativeLibrary { get; }

    public bool IsHResult { get; }

    private static string CreateMessage(
        string operation,
        int errorCode,
        string? library,
        bool isHResult)
    {
        var target = library is null ? operation : $"{operation} in {library}";
        if (isHResult)
        {
            return $"{target} failed with HRESULT 0x{errorCode:X8}.";
        }

        var systemMessage = errorCode == 0
            ? "no Win32 error was reported"
            : new Win32Exception(errorCode).Message;

        return $"{target} failed with Win32 error {errorCode}: {systemMessage}";
    }
}
