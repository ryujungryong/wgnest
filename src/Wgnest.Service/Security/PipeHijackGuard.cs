using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace Wgnest.Service.Security;

public static class PipeHijackGuard
{
    private const string AdministratorsSid = "S-1-5-32-544";
    private const string SystemSid = "S-1-5-18";

    public static void EnsureSafeToBind(string pipeName, ILogger logger)
    {
        var pipePath = PipeSecurityInspector.GetPipePath(pipeName);
        using var handle = NativeMethods.CreateFile(
            pipePath,
            NativeMethods.ReadControl | NativeMethods.FileReadAttributes,
            NativeMethods.FileShareRead | NativeMethods.FileShareWrite,
            IntPtr.Zero,
            NativeMethods.OpenExisting,
            0,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastWin32Error();
            if (error is NativeMethods.ErrorFileNotFound or NativeMethods.ErrorPathNotFound)
            {
                logger.LogInformation(
                    "No existing named pipe at {PipePath}; binding is safe.",
                    pipePath);
                return;
            }

            if (error == NativeMethods.ErrorPipeBusy)
            {
                logger.LogError(
                    "Existing named pipe at {PipePath} is busy and its owner cannot be verified.",
                    pipePath);
                throw new InvalidOperationException(
                    $"Named pipe '{pipeName}' already exists but is busy; "
                    + "refusing to bind because its owner cannot be verified.");
            }

            logger.LogError(
                "Existing named pipe at {PipePath} cannot be inspected (Win32 {Error}).",
                pipePath,
                error);
            throw new InvalidOperationException(
                $"Named pipe '{pipeName}' already exists but could not be inspected "
                + $"(Win32 error {error}); refusing to bind.",
                new Win32Exception(error));
        }

        var sddl = PipeSecurityInspector.ReadSddlAndOwner(handle, out var ownerSid);
        if (!string.Equals(ownerSid, AdministratorsSid, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(ownerSid, SystemSid, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogError(
                "Existing named pipe at {PipePath} is owned by {OwnerSid}; "
                + "expected BUILTIN\\Administrators or NT AUTHORITY\\SYSTEM. SDDL: {Sddl}",
                pipePath,
                ownerSid,
                sddl);
            throw new InvalidOperationException(
                $"Named pipe '{pipeName}' already exists and is owned by '{ownerSid}', "
                + "not BUILTIN\\Administrators or NT AUTHORITY\\SYSTEM.");
        }

        logger.LogError(
            "Existing named pipe at {PipePath} is owned by {OwnerSid} (trusted), "
            + "but the name is already in use. SDDL: {Sddl}",
            pipePath,
            ownerSid,
            sddl);
        throw new InvalidOperationException(
            $"Named pipe '{pipeName}' already exists and is owned by '{ownerSid}'.");
    }
}
