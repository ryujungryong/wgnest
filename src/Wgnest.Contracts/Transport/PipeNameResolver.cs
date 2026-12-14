using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Wgnest.Contracts.Transport;

public static partial class PipeNameResolver
{
    public const string ConfigurationFileName = "wgnest-ipc.json";

    public static string ResolvePath()
        => $@"\\.\pipe\{Resolve()}";

    public static string Resolve(string? configurationPath = null)
    {
        var path = configurationPath
            ?? Path.Combine(AppContext.BaseDirectory, ConfigurationFileName);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"IPC configuration was not found at '{path}'.",
                path);
        }

        var json = File.ReadAllText(path);
        var settings = JsonSerializer.Deserialize<IpcSettings>(
            json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (settings is null)
        {
            throw new InvalidDataException($"IPC configuration at '{path}' is empty.");
        }

        ValidatePrefix(settings.PipePrefix);

        if (string.IsNullOrWhiteSpace(settings.PipeNamespace))
        {
            throw new InvalidDataException(
                $"IPC configuration at '{path}' must define pipeNamespace.");
        }

        // The pipe instance is scoped to the machine, not the interactive user:
        // the service runs as LocalSystem while clients run as ordinary users.
        var material = $"{settings.PipeNamespace}|{Environment.MachineName.ToUpperInvariant()}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(material));
        var instance = new Guid(hash.AsSpan(0, 16));

        return $"{settings.PipePrefix}-{instance:D}";
    }

    private static void ValidatePrefix(string prefix)
    {
        if (string.IsNullOrWhiteSpace(prefix) || !PipePrefixPattern().IsMatch(prefix))
        {
            throw new InvalidDataException(
                "pipePrefix must contain only letters, digits, dots, hyphens, or underscores.");
        }
    }

    [GeneratedRegex("^[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex PipePrefixPattern();
}
