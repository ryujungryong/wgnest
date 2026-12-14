namespace Wgnest.Tunnel.Native;

public sealed class NativeBinariesMissingException : DllNotFoundException
{
    public NativeBinariesMissingException(
        IReadOnlyList<string> missingFiles,
        IReadOnlyList<string> expectedPaths)
        : base(CreateMessage(missingFiles, expectedPaths))
    {
        MissingFiles = missingFiles;
        ExpectedPaths = expectedPaths;
    }

    public IReadOnlyList<string> MissingFiles { get; }

    public IReadOnlyList<string> ExpectedPaths { get; }

    private static string CreateMessage(
        IReadOnlyList<string> missingFiles,
        IReadOnlyList<string> expectedPaths)
    {
        var files = string.Join(", ", missingFiles);
        var paths = string.Join("; ", expectedPaths.Select(path => $"'{path}'"));

        return "Native binaries not installed: " + files + ". " +
               "Expected at " + paths + ". " +
               "See src/Wgnest.Tunnel/Native/README.md for official downloads.";
    }
}
