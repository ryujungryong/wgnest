using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Wgnest.Service.Security;

public static class PipeSecurityInspector
{
    public static string ReadPipeSddl(string pipeName)
    {
        using var handle = OpenExistingPipe(pipeName);
        return ReadSddlAndOwner(handle, out _);
    }

    internal static SafeFileHandle OpenExistingPipe(string pipeName)
    {
        var handle = NativeMethods.CreateFile(
            GetPipePath(pipeName),
            NativeMethods.ReadControl | NativeMethods.FileReadAttributes,
            NativeMethods.FileShareRead | NativeMethods.FileShareWrite,
            IntPtr.Zero,
            NativeMethods.OpenExisting,
            0,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error, $"Unable to open pipe '{pipeName}' for inspection.");
        }

        return handle;
    }

    internal static string ReadSddlAndOwner(SafeFileHandle handle, out string ownerSid)
    {
        const uint requested = NativeMethods.OwnerSecurityInformation
            | NativeMethods.GroupSecurityInformation
            | NativeMethods.DaclSecurityInformation;

        var error = NativeMethods.GetSecurityInfo(
            handle,
            NativeMethods.SeKernelObject,
            requested,
            out var owner,
            out _,
            out _,
            out _,
            out var securityDescriptor);

        if (error != 0)
        {
            throw new Win32Exception((int)error, "GetSecurityInfo failed for named pipe.");
        }

        try
        {
            if (!NativeMethods.ConvertSidToStringSid(owner, out var ownerSidPointer))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "ConvertSidToStringSid failed for named pipe owner.");
            }

            try
            {
                ownerSid = Marshal.PtrToStringUni(ownerSidPointer)
                    ?? throw new InvalidOperationException("Named pipe owner SID was empty.");
            }
            finally
            {
                NativeMethods.LocalFree(ownerSidPointer);
            }

            if (!NativeMethods.ConvertSecurityDescriptorToStringSecurityDescriptor(
                    securityDescriptor,
                    NativeMethods.SddlRevision1,
                    requested,
                    out var sddlPointer,
                    out _))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "ConvertSecurityDescriptorToStringSecurityDescriptor failed for named pipe.");
            }

            try
            {
                return Marshal.PtrToStringUni(sddlPointer)
                    ?? throw new InvalidOperationException("Named pipe SDDL was empty.");
            }
            finally
            {
                NativeMethods.LocalFree(sddlPointer);
            }
        }
        finally
        {
            NativeMethods.LocalFree(securityDescriptor);
        }
    }

    internal static string GetPipePath(string pipeName)
        => pipeName.StartsWith(@"\\.\pipe\", StringComparison.OrdinalIgnoreCase)
            ? pipeName
            : $@"\\.\pipe\{pipeName}";
}
