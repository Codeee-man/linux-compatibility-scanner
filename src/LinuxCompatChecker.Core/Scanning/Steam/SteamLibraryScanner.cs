using System.Text.RegularExpressions;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.IO;
using LinuxCompatChecker.Core.Scanning.Registry;

namespace LinuxCompatChecker.Core.Scanning.Steam;

/// <summary>
/// Lists installed Steam games by reading <c>libraryfolders.vdf</c> and every library's <c>appmanifest_*.acf</c>
/// (read-only). Steam tools and runtimes (Proton, Steam Linux Runtime, redistributables) are filtered out.
/// Library paths are only used locally to locate manifests; they are never stored in results.
/// </summary>
public sealed partial class SteamLibraryScanner : IAppScanner
{
    /// <summary>AppIDs of Steam tools/runtimes that are not games.</summary>
    public static IReadOnlySet<int> ExcludedAppIds { get; } = new HashSet<int>
    {
        480,     // Spacewar (Steamworks test app)
        228980,  // Steamworks Common Redistributables
        1070560, // Steam Linux Runtime 1.0 (scout)
        1391110, // Steam Linux Runtime 2.0 (soldier)
        1628350, // Steam Linux Runtime 3.0 (sniper)
        1493710, // Proton Experimental
        2180100, // Proton Hotfix
        1826330, // Proton EasyAntiCheat Runtime
        1161040, // Proton BattlEye Runtime
    };

    private readonly IRegistryReader _registry;
    private readonly IFileSystem _fileSystem;
    private readonly ScanLog? _log;
    private readonly string? _steamRootOverride;

    /// <summary>Creates the scanner.</summary>
    /// <param name="registry">Read-only registry used to locate Steam.</param>
    /// <param name="fileSystem">Read-only file system.</param>
    /// <param name="log">Optional log sink.</param>
    /// <param name="steamRoot">Optional explicit Steam root (skips registry lookup).</param>
    public SteamLibraryScanner(IRegistryReader registry, IFileSystem fileSystem, ScanLog? log = null, string? steamRoot = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _log = log;
        _steamRootOverride = steamRoot;
    }

    /// <inheritdoc />
    public string Name => "Steam Library";

    /// <summary>Returns <see langword="true"/> for Steam tools/runtimes that should not be listed as games.</summary>
    public static bool IsExcluded(SteamAppManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return ExcludedAppIds.Contains(manifest.AppId) || ExcludedNameRegex().IsMatch(manifest.Name);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ScannedApp>> ScanAsync(CancellationToken cancellationToken)
    {
        var steamRoot = _steamRootOverride ?? SteamLocator.FindSteamRoot(_registry, _fileSystem);
        if (steamRoot is null || !_fileSystem.DirectoryExists(steamRoot))
        {
            _log?.Info("Steam: installation not found");
            return [];
        }

        var libraries = await GetLibraryFoldersAsync(steamRoot, cancellationToken).ConfigureAwait(false);
        var games = new Dictionary<int, ScannedApp>();
        var skipped = 0;
        var filtered = 0;

        foreach (var library in libraries)
        {
            var steamApps = Path.Combine(library, "steamapps");
            if (!_fileSystem.DirectoryExists(steamApps))
            {
                continue;
            }

            foreach (var manifestPath in SafeEnumerate(steamApps, "appmanifest_*.acf"))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var manifest = await TryReadManifestAsync(manifestPath, cancellationToken).ConfigureAwait(false);
                if (manifest is null)
                {
                    skipped++;
                    continue;
                }

                if (IsExcluded(manifest))
                {
                    filtered++;
                    continue;
                }

                games.TryAdd(manifest.AppId, new ScannedApp
                {
                    DisplayName = manifest.Name,
                    Type = AppItemType.Game,
                    Source = ScanSource.Steam,
                    SteamAppId = manifest.AppId,
                });
            }
        }

        _log?.Info($"Steam: {games.Count} game(s) in {libraries.Count} library folder(s), {filtered} tool/runtime entr{(filtered == 1 ? "y" : "ies")} filtered");
        if (skipped > 0)
        {
            _log?.Warning($"Steam: {skipped} unreadable app manifest(s) skipped");
        }

        return games.Values.ToList();
    }

    private async Task<IReadOnlyList<string>> GetLibraryFoldersAsync(string steamRoot, CancellationToken cancellationToken)
    {
        var libraries = new List<string> { steamRoot };
        string[] candidates =
        [
            Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf"),
            Path.Combine(steamRoot, "config", "libraryfolders.vdf"),
        ];

        foreach (var vdfPath in candidates.Where(_fileSystem.FileExists))
        {
            try
            {
                var text = await _fileSystem.ReadAllTextAsync(vdfPath, cancellationToken).ConfigureAwait(false);
                libraries.AddRange(SteamFileParser.ParseLibraryFolders(text));
                break;
            }
            catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                _log?.Warning("Steam: library folder list could not be read; scanning the main library only");
            }
        }

        return libraries
            .DistinctBy(NormalizePathKey, StringComparer.Ordinal)
            .ToList();
    }

    private async Task<SteamAppManifest?> TryReadManifestAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var text = await _fileSystem.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            return SteamFileParser.ParseAppManifest(text);
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private IEnumerable<string> SafeEnumerate(string directory, string pattern)
    {
        try
        {
            return _fileSystem.EnumerateFiles(directory, pattern).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return [];
        }
    }

    private static string NormalizePathKey(string path) =>
        path.Replace('/', '\\').TrimEnd('\\').ToUpperInvariant();

    [GeneratedRegex(
        @"^(?:Proton (?:\d|Experimental|Hotfix|Next|EasyAntiCheat Runtime|BattlEye Runtime)|Steam Linux Runtime|Steamworks Common Redistributables|Steamworks Shared|Source SDK Base \d)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExcludedNameRegex();
}
