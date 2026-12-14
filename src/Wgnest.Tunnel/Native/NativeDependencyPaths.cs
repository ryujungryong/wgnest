using System.Runtime.InteropServices;

namespace Wgnest.Tunnel.Native;

public static class NativeDependencyPaths
{
    public const string WintunFileName = "wintun.dll";
    public const string WireGuardFileName = "wireguard.dll";

    public static string ArchitectureFolder
        => RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            Architecture.X86 => "x86",
            var architecture => architecture.ToString().ToLowerInvariant()
        };

    public static IReadOnlyList<string> GetCandidates(string fileName)
        =>
        [
            Path.Combine(AppContext.BaseDirectory, fileName),
            Path.Combine(AppContext.BaseDirectory, ArchitectureFolder, fileName)
        ];

    public static string? Find(string fileName)
        => GetCandidates(fileName).FirstOrDefault(File.Exists);

    public static void ThrowIfMissing(params string[] fileNames)
    {
        var missingFiles = new List<string>();
        var expectedPaths = new List<string>();

        foreach (var fileName in fileNames)
        {
            if (Find(fileName) is not null)
            {
                continue;
            }

            missingFiles.Add(fileName);
            expectedPaths.AddRange(GetCandidates(fileName));
        }

        if (missingFiles.Count > 0)
        {
            throw new NativeBinariesMissingException(missingFiles, expectedPaths);
        }
    }
}
