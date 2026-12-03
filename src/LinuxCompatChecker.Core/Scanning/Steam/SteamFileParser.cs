using System.Globalization;

namespace LinuxCompatChecker.Core.Scanning.Steam;

/// <summary>Extracts library folders and app manifests from Steam's KeyValues files.</summary>
public static class SteamFileParser
{
    /// <summary>
    /// Returns the library folder paths listed in <c>libraryfolders.vdf</c>. Supports the modern nested format
    /// (<c>"0" { "path" "..." }</c>) and the legacy flat format (<c>"1" "D:\\SteamLibrary"</c>).
    /// </summary>
    /// <exception cref="FormatException">The text is not valid KeyValues.</exception>
    public static IReadOnlyList<string> ParseLibraryFolders(string vdfText)
    {
        var root = VdfParser.Parse(vdfText);
        var block = root["libraryfolders"] ?? root.Children.FirstOrDefault(c => c.Value is null);
        if (block is null)
        {
            return [];
        }

        var paths = new List<string>();
        foreach (var child in block.Children)
        {
            if (!int.TryParse(child.Key, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                continue; // e.g. "TimeNextStatsReport", "ContentStatsID"
            }

            var path = child.Value ?? child.GetString("path");
            if (!string.IsNullOrWhiteSpace(path))
            {
                paths.Add(path.Trim());
            }
        }

        return paths;
    }

    /// <summary>
    /// Reads <c>appid</c> and <c>name</c> from an <c>appmanifest_*.acf</c> document.
    /// Returns <see langword="null"/> if either is missing or the AppID is not a positive integer.
    /// </summary>
    /// <exception cref="FormatException">The text is not valid KeyValues.</exception>
    public static SteamAppManifest? ParseAppManifest(string acfText)
    {
        var root = VdfParser.Parse(acfText);
        var state = root["AppState"];
        if (state is null)
        {
            return null;
        }

        var name = state.GetString("name")?.Trim();
        if (string.IsNullOrEmpty(name)
            || !int.TryParse(state.GetString("appid"), NumberStyles.None, CultureInfo.InvariantCulture, out var appId)
            || appId <= 0)
        {
            return null;
        }

        return new SteamAppManifest(appId, name);
    }
}

/// <summary>Public data read from a Steam app manifest. The install directory is deliberately not captured.</summary>
/// <param name="AppId">Public Steam AppID.</param>
/// <param name="Name">Game or tool name.</param>
public sealed record SteamAppManifest(int AppId, string Name);
