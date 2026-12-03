using System.Text;
using System.Text.Json;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.IO;
using LinuxCompatChecker.Core.Scanning.Registry;

namespace LinuxCompatChecker.Core.Scanning.Epic;

/// <summary>
/// Lists installed Epic Games Launcher games by reading its install manifests (<c>*.item</c> JSON, read-only) from
/// <c>%ProgramData%\Epic\EpicGamesLauncher\Data\Manifests</c>, falling back to the launcher's registered
/// <c>AppDataPath</c>. Only <see cref="ManifestFields"/> are extracted; install locations, executables, launch
/// arguments and account/user IDs are never extracted or stored. Incomplete installs, Unreal Engine builds, plugins
/// and DLC/add-ons are skipped. The manifest folder path is used only locally to enumerate files.
/// </summary>
public sealed class EpicGamesScanner : IAppScanner
{
    /// <summary>Publisher reported for Epic games.</summary>
    public const string EpicPublisher = "Epic Games";

    /// <summary>Largest manifest file that is parsed (real manifests are a few KB).</summary>
    public const int MaxManifestLength = 1024 * 1024;

    /// <summary>Launcher registry keys holding <c>AppDataPath</c> (HKLM), in lookup order.</summary>
    public static IReadOnlyList<string> LauncherKeys { get; } =
    [
        @"SOFTWARE\WOW6432Node\Epic Games\EpicGamesLauncher",
        @"SOFTWARE\Epic Games\EpicGamesLauncher",
    ];

    /// <summary>The only manifest fields that are extracted. Everything else is skipped without being materialized.</summary>
    public static IReadOnlyList<string> ManifestFields { get; } =
    [
        "DisplayName", "AppName", "CatalogItemId", "CatalogNamespace", "MainGameAppName", "bIsIncompleteInstall", "AppCategories",
    ];

    private static readonly HashSet<string> ExcludedCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        "engines", "plugins", "addons", "addons/launchable", "dlc", "digitalextras",
    };

    private readonly IRegistryReader _registry;
    private readonly IFileSystem _fileSystem;
    private readonly ScanLog? _log;
    private readonly string? _programData;

    /// <summary>Creates the scanner.</summary>
    /// <param name="registry">Read-only registry used to locate a relocated launcher data folder.</param>
    /// <param name="fileSystem">Read-only file system.</param>
    /// <param name="log">Optional log sink.</param>
    /// <param name="programDataPath">
    /// <c>%ProgramData%</c>; defaults to <see cref="Environment.SpecialFolder.CommonApplicationData"/>.
    /// </param>
    public EpicGamesScanner(IRegistryReader registry, IFileSystem fileSystem, ScanLog? log = null, string? programDataPath = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _log = log;
        _programData = programDataPath ?? SafeProgramData();
    }

    /// <inheritdoc />
    public string Name => "Epic Games";

    /// <inheritdoc />
    public async Task<IReadOnlyList<ScannedApp>> ScanAsync(CancellationToken cancellationToken)
    {
        var manifests = FindManifestDirectory();
        if (manifests is null)
        {
            _log?.Info("Epic Games: launcher manifests not found");
            return [];
        }

        var games = new Dictionary<string, ScannedApp>(StringComparer.OrdinalIgnoreCase);
        var skipped = 0;
        var unreadable = 0;

        IEnumerable<string> files;
        try
        {
            files = _fileSystem.EnumerateFiles(manifests, "*.item").ToList();
        }
        catch (Exception ex) when (IsIoFailure(ex))
        {
            _log?.Warning("Epic Games: manifest folder unreadable; skipped");
            return [];
        }

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string text;
            try
            {
                text = await _fileSystem.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (IsIoFailure(ex))
            {
                unreadable++;
                continue;
            }

            EpicManifest? manifest;
            try
            {
                manifest = text.Length > MaxManifestLength ? null : ParseManifest(text);
            }
            catch (JsonException)
            {
                manifest = null;
            }

            if (manifest is null)
            {
                unreadable++;
                continue;
            }

            if (!IsInstalledGame(manifest))
            {
                skipped++;
                continue;
            }

            games.TryAdd(manifest.AppName!, new ScannedApp
            {
                DisplayName = manifest.DisplayName!,
                Publisher = EpicPublisher,
                Type = AppItemType.Game,
                Source = ScanSource.Epic,
                EpicAppName = manifest.AppName,
                EpicCatalogNamespace = manifest.CatalogNamespace,
            });
        }

        _log?.Info($"Epic Games: {games.Count} game(s) found, {skipped} incomplete/engine/DLC item(s) skipped");
        if (unreadable > 0)
        {
            // Only a count is logged: file names and paths can identify the machine or user.
            _log?.Warning($"Epic Games: {unreadable} unreadable manifest(s) skipped");
        }

        return games.Values.ToList();
    }

    /// <summary>
    /// Extracts only <see cref="ManifestFields"/> from an Epic <c>*.item</c> manifest. Returns <see langword="null"/>
    /// when the document is not a JSON object.
    /// </summary>
    /// <exception cref="JsonException">The text is not valid JSON.</exception>
    public static EpicManifest? ParseManifest(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json), new JsonReaderOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            MaxDepth = 16,
        });

        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            return null;
        }

        var manifest = new EpicManifest();
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var property = reader.GetString();
            reader.Read();
            switch (property)
            {
                case "DisplayName":
                    manifest = manifest with { DisplayName = ReadString(ref reader) };
                    break;
                case "AppName":
                    manifest = manifest with { AppName = ReadString(ref reader) };
                    break;
                case "CatalogItemId":
                    manifest = manifest with { CatalogItemId = ReadString(ref reader) };
                    break;
                case "CatalogNamespace":
                    manifest = manifest with { CatalogNamespace = ReadString(ref reader) };
                    break;
                case "MainGameAppName":
                    manifest = manifest with { MainGameAppName = ReadString(ref reader) };
                    break;
                case "bIsIncompleteInstall":
                    manifest = manifest with { IsIncompleteInstall = reader.TokenType == JsonTokenType.True };
                    reader.Skip();
                    break;
                case "AppCategories":
                    manifest = manifest with { AppCategories = ReadStringArray(ref reader) };
                    break;
                default:
                    reader.Skip(); // InstallLocation, LaunchExecutable, account IDs, ... are never materialized
                    break;
            }
        }

        return manifest;
    }

    /// <summary>
    /// <see langword="true"/> for complete installs of base games: not an Unreal Engine build, plugin or DLC/add-on
    /// (<c>MainGameAppName</c> pointing at another app), and listed in the <c>games</c> category when categories exist.
    /// </summary>
    public static bool IsInstalledGame(EpicManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (manifest.IsIncompleteInstall
            || string.IsNullOrWhiteSpace(manifest.DisplayName)
            || string.IsNullOrWhiteSpace(manifest.AppName)
            || manifest.AppName.StartsWith("UE_", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(manifest.MainGameAppName)
            && !string.Equals(manifest.MainGameAppName, manifest.AppName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var categories = manifest.AppCategories;
        if (categories.Any(ExcludedCategories.Contains))
        {
            return false;
        }

        return categories.Count == 0 || categories.Contains("games", StringComparer.OrdinalIgnoreCase);
    }

    private string? FindManifestDirectory()
    {
        if (!string.IsNullOrWhiteSpace(_programData))
        {
            var defaultPath = Path.Combine(_programData, "Epic", "EpicGamesLauncher", "Data", "Manifests");
            if (_fileSystem.DirectoryExists(defaultPath))
            {
                return defaultPath;
            }
        }

        foreach (var key in LauncherKeys)
        {
            string? appData;
            try
            {
                appData = _registry.GetValues(RegistryRoot.LocalMachine, key, ["AppDataPath"]).TryGetValue("AppDataPath", out var value)
                    ? (value as string)?.Trim().TrimEnd('\\', '/')
                    : null;
            }
            catch (Exception ex) when (RegistryAccess.IsAccessFailure(ex))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(appData))
            {
                continue;
            }

            var manifests = Path.Combine(appData, "Manifests");
            if (_fileSystem.DirectoryExists(manifests))
            {
                return manifests;
            }
        }

        return null;
    }

    private static string? ReadString(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            reader.Skip();
            return null;
        }

        var value = reader.GetString()?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static IReadOnlyList<string> ReadStringArray(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            reader.Skip();
            return [];
        }

        var values = new List<string>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.String && reader.GetString()?.Trim() is { Length: > 0 } value)
            {
                values.Add(value);
            }
            else
            {
                reader.Skip();
            }
        }

        return values;
    }

    private static bool IsIoFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Security.SecurityException;

    private static string? SafeProgramData()
    {
        try
        {
            var path = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            return string.IsNullOrWhiteSpace(path) ? null : path;
        }
        catch (PlatformNotSupportedException)
        {
            return null;
        }
    }
}

/// <summary>The public fields extracted from an Epic Games Launcher install manifest. Holds no paths or account data.</summary>
public sealed record EpicManifest
{
    /// <summary>Title shown in the launcher.</summary>
    public string? DisplayName { get; init; }

    /// <summary>Public catalog app name (e.g. <c>Fortnite</c>).</summary>
    public string? AppName { get; init; }

    /// <summary>Public catalog item ID.</summary>
    public string? CatalogItemId { get; init; }

    /// <summary>Public catalog namespace (AreWeAntiCheatYet <c>storeIds.epic.namespace</c>).</summary>
    public string? CatalogNamespace { get; init; }

    /// <summary>App name of the base game; differs from <see cref="AppName"/> for DLC/add-ons.</summary>
    public string? MainGameAppName { get; init; }

    /// <summary><see langword="true"/> while an install or update is unfinished.</summary>
    public bool IsIncompleteInstall { get; init; }

    /// <summary>Launcher categories such as <c>games</c>, <c>engines</c>, <c>plugins</c> or <c>addons</c>.</summary>
    public IReadOnlyList<string> AppCategories { get; init; } = [];
}
