using LinuxCompatChecker.Core.IO;
using LinuxCompatChecker.Core.Scanning.Registry;

namespace LinuxCompatChecker.Core.Scanning.Steam;

/// <summary>Finds the Steam installation directory (read-only).</summary>
public static class SteamLocator
{
    /// <summary>Default Steam location used when the registry has no entry.</summary>
    public const string DefaultSteamPath = @"C:\Program Files (x86)\Steam";

    /// <summary>
    /// Tries, in order: <c>HKCU\Software\Valve\Steam\SteamPath</c>,
    /// <c>HKLM\SOFTWARE\WOW6432Node\Valve\Steam\InstallPath</c>, <c>HKLM\SOFTWARE\Valve\Steam\InstallPath</c>
    /// and <see cref="DefaultSteamPath"/>. Returns the first existing directory, or <see langword="null"/>.
    /// </summary>
    public static string? FindSteamRoot(IRegistryReader registry, IFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(fileSystem);

        IEnumerable<string?> candidates =
        [
            Read(registry, RegistryRoot.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
            Read(registry, RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
            Read(registry, RegistryRoot.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
            DefaultSteamPath,
        ];

        return candidates
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c!.Trim())
            .FirstOrDefault(fileSystem.DirectoryExists);
    }

    private static string? Read(IRegistryReader registry, RegistryRoot root, string path, string valueName)
    {
        try
        {
            return registry.GetValues(root, path, [valueName]).TryGetValue(valueName, out var value) ? value as string : null;
        }
        catch (Exception ex) when (Registry.RegistryAccess.IsAccessFailure(ex))
        {
            return null; // try the next candidate location
        }
    }
}
