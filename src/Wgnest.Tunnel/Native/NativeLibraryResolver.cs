using System.Reflection;
using System.Runtime.InteropServices;

namespace Wgnest.Tunnel.Native;

internal static class NativeLibraryResolver
{
    private static readonly string[] KnownLibraries =
    [
        NativeDependencyPaths.WintunFileName,
        NativeDependencyPaths.WireGuardFileName
    ];

    private static int _registered;

    internal static void EnsureRegistered()
    {
        if (Interlocked.Exchange(ref _registered, 1) != 0)
        {
            return;
        }

        NativeLibrary.SetDllImportResolver(
            typeof(NativeLibraryResolver).Assembly,
            Resolve);
    }

    private static IntPtr Resolve(
        string libraryName,
        Assembly assembly,
        DllImportSearchPath? searchPath)
    {
        var fileName = Path.GetFileName(libraryName);
        if (!KnownLibraries.Contains(fileName, StringComparer.OrdinalIgnoreCase))
        {
            return IntPtr.Zero;
        }

        var resolvedPath = NativeDependencyPaths.Find(fileName);
        if (resolvedPath is null)
        {
            var expected = NativeDependencyPaths.GetCandidates(fileName);
            throw new NativeBinariesMissingException([fileName], expected);
        }

        return LoadNativeLibrary(resolvedPath, fileName);
    }

    internal static IntPtr LoadNativeLibrary(
        string resolvedPath,
        string fileName)
    {
        try
        {
            return NativeLibrary.Load(resolvedPath);
        }
        catch (BadImageFormatException exception)
        {
            throw new NativeOperationException(
                "NativeLibrary.Load",
                exception.HResult,
                fileName,
                exception,
                isHResult: true);
        }
    }
}
