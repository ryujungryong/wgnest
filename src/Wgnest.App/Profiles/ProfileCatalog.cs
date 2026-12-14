using System.Text.Json;
using Wgnest.App.ViewModels;
using Wgnest.Contracts;

namespace Wgnest.App.Profiles;

public static class ProfileCatalog
{
    public const string FileName = "wgnest-profiles.json";

    public static IReadOnlyList<VpnProfile> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, FileName);
        if (!File.Exists(path))
        {
            return Array.Empty<VpnProfile>();
        }

        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (Exception exception)
            when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            return Array.Empty<VpnProfile>();
        }
    }

    internal static IReadOnlyList<VpnProfile> Parse(string json)
    {
        var entries = JsonSerializer.Deserialize<List<ProfileEntry>>(
            json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (entries is null)
        {
            return Array.Empty<VpnProfile>();
        }

        return entries
            .Where(entry => entry is not null && !string.IsNullOrWhiteSpace(entry.Name))
            .Select(entry => new VpnProfile(
                entry.Name!,
                new ConnectRequest
                {
                    ServerEndpoint = entry.ServerEndpoint ?? "",
                    ServerPublicKey = entry.ServerPublicKey ?? "",
                    AssignedAddress = entry.AssignedAddress ?? "",
                    DnsServer = entry.DnsServer ?? ""
                }))
            .ToArray();
    }

    private sealed class ProfileEntry
    {
        public string? Name { get; set; }

        public string? ServerEndpoint { get; set; }

        public string? ServerPublicKey { get; set; }

        public string? AssignedAddress { get; set; }

        public string? DnsServer { get; set; }
    }
}
