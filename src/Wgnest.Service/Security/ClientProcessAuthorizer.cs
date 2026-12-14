using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace Wgnest.Service.Security;

public sealed class ClientProcessAuthorizer
{
    public const int UnauthenticatedExitCode = 10;

    private readonly string[] _allowedPaths;
    private readonly ILogger<ClientProcessAuthorizer> _logger;

    public ClientProcessAuthorizer(
        IConfiguration configuration,
        ILogger<ClientProcessAuthorizer> logger)
    {
        _logger = logger;

        var configured = configuration
            .GetSection("Wgnest:AllowedClientPaths")
            .GetChildren()
            .Select(child => child.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .Select(NormalizePath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (configured.Length == 0)
        {
            // With no explicit installation paths, permit only the service image
            // itself. This keeps the in-process pipe harness working without
            // silently opening the service to arbitrary local processes.
            var self = Environment.ProcessPath;
            configured = string.IsNullOrWhiteSpace(self)
                ? []
                : [NormalizePath(self)];

            _logger.LogWarning(
                "No Wgnest:AllowedClientPaths configured; only the service process image "
                + "{ServiceImage} is authorized.",
                configured.FirstOrDefault() ?? "<unresolved>");
        }

        _allowedPaths = configured;
    }

    public ClientAuthorizationResult Authorize(NamedPipeServerStream pipe)
    {
        if (!NativeMethods.GetNamedPipeClientProcessId(
                pipe.SafePipeHandle,
                out var processId))
        {
            return Reject(
                0,
                null,
                $"GetNamedPipeClientProcessId failed with Win32 error "
                + $"{Marshal.GetLastWin32Error()}.");
        }

        using var process = NativeMethods.OpenProcess(
            NativeMethods.ProcessQueryLimitedInformation,
            false,
            processId);

        if (process.IsInvalid)
        {
            return Reject(
                processId,
                null,
                $"OpenProcess failed with Win32 error {Marshal.GetLastWin32Error()}.");
        }

        var buffer = new char[32768];
        uint length = (uint)buffer.Length;
        bool resolved;
        unsafe
        {
            fixed (char* pointer = buffer)
            {
                resolved = NativeMethods.QueryFullProcessImageName(
                    process,
                    0,
                    pointer,
                    ref length);
            }
        }

        if (!resolved || length == 0)
        {
            return Reject(
                processId,
                null,
                $"QueryFullProcessImageName failed with Win32 error "
                + $"{Marshal.GetLastWin32Error()}.");
        }

        var imagePath = Path.GetFullPath(new string(buffer, 0, (int)length));
        var allowed = _allowedPaths.Any(candidate => IsWithin(imagePath, candidate));
        if (!allowed)
        {
            return Reject(
                processId,
                imagePath,
                "Client image path is outside the configured installation paths.");
        }

        return new ClientAuthorizationResult(true, processId, imagePath, "Authorized.");
    }

    private ClientAuthorizationResult Reject(
        uint processId,
        string? imagePath,
        string reason)
    {
        _logger.LogWarning(
            "Rejected named-pipe client. PID={ProcessId}; Path={ImagePath}; Reason={Reason}",
            processId,
            imagePath ?? "<unresolved>",
            reason);

        return new ClientAuthorizationResult(false, processId, imagePath, reason);
    }

    private static string NormalizePath(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception exception) when (
            exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            throw new InvalidDataException(
                $"Invalid Wgnest:AllowedClientPaths entry '{path}'.",
                exception);
        }
    }

    private static bool IsWithin(string imagePath, string allowedPath)
    {
        if (string.Equals(imagePath, allowedPath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var prefix = allowedPath.TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        return imagePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}

public readonly record struct ClientAuthorizationResult(
    bool Allowed,
    uint ProcessId,
    string? ImagePath,
    string Reason);
