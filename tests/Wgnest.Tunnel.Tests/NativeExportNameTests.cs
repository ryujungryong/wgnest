using System.Reflection;
using System.Runtime.InteropServices;
using Wgnest.Tunnel.Native;
using Xunit;

namespace Wgnest.Tunnel.Tests;

/// <summary>
/// A P/Invoke entry point that does not match the DLL export name compiles
/// cleanly and only fails at runtime on a machine that has the binaries, so
/// these compare the declared entry points against the real export tables.
/// Loading a library for name resolution needs no elevation.
/// </summary>
public sealed class NativeExportNameTests
{
    public static TheoryData<string, Type> ApiTypes =>
        new()
        {
            { NativeDependencyPaths.WintunFileName, typeof(WintunApi) },
            { NativeDependencyPaths.WireGuardFileName, typeof(WireGuardApi) }
        };

    [Theory]
    [MemberData(nameof(ApiTypes))]
    public void EveryDeclaredEntryPointExistsInTheInstalledBinary(
        string fileName,
        Type apiType)
    {
        var path = NativeDependencyPaths.Find(fileName);
        if (path is null)
        {
            return;
        }

        var handle = NativeLibrary.Load(path);
        try
        {
            var declared = DeclaredEntryPoints(apiType);
            Assert.NotEmpty(declared);

            foreach (var entryPoint in declared)
            {
                Assert.True(
                    NativeLibrary.TryGetExport(handle, entryPoint, out _),
                    $"{apiType.Name} declares entry point '{entryPoint}', but " +
                    $"{fileName} does not export it. The P/Invoke will fail with " +
                    "EntryPointNotFoundException at runtime.");
            }
        }
        finally
        {
            NativeLibrary.Free(handle);
        }
    }

    private static IReadOnlyList<string> DeclaredEntryPoints(Type apiType)
    {
        var entryPoints = new List<string>();

        foreach (var method in apiType.GetMethods(
            BindingFlags.Static |
            BindingFlags.Public |
            BindingFlags.NonPublic |
            BindingFlags.DeclaredOnly))
        {
            // Skip the compiler-generated stubs; only the declared methods
            // carry the entry point this test is checking.
            if (method.Name.Contains('<'))
            {
                continue;
            }

            foreach (var attribute in method.GetCustomAttributes())
            {
                var attributeType = attribute.GetType();
                if (attributeType.Name is not ("LibraryImportAttribute" or "DllImportAttribute"))
                {
                    continue;
                }

                var entryPoint = attributeType
                    .GetProperty("EntryPoint")?
                    .GetValue(attribute) as string;

                Assert.False(
                    string.IsNullOrWhiteSpace(entryPoint),
                    $"{apiType.Name}.{method.Name} has no EntryPoint; add one so the " +
                    "export name is checked against the binary.");

                entryPoints.Add(entryPoint!);
            }
        }

        return entryPoints;
    }
}
