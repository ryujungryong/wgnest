using Wgnest.Tunnel;

namespace Wgnest.Service;

public sealed class ServiceProfileLoader
{
    private readonly string _profilePath;

    public ServiceProfileLoader()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Wgnest",
            "profiles",
            "active.conf"))
    {
    }

    public ServiceProfileLoader(string profilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profilePath);
        _profilePath = Path.GetFullPath(profilePath);
    }

    public string ProfilePath => _profilePath;

    public TunnelConfiguration Load()
    {
        if (!File.Exists(_profilePath))
        {
            throw new FileNotFoundException(
                $"The active WireGuard profile was not found at '{_profilePath}'.",
                _profilePath);
        }

        return TunnelConfiguration.ParseFile(_profilePath);
    }
}
