using System.Text.RegularExpressions;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.Scanning.Registry;

namespace LinuxCompatChecker.Core.Scanning.Gog;

/// <summary>
/// Lists installed GOG games from <c>HKLM\SOFTWARE\(WOW6432Node\)GOG.com\Games</c> (read-only). Only the public
/// <c>gameID</c> and <c>gameName</c> values are read — never install paths, executables or user directories.
/// </summary>
public sealed partial class GogLibraryScanner : IAppScanner
{
    /// <summary>Publisher assigned to GOG games.</summary>
    public const string GogPublisher = "GOG.com";

    /// <summary>Registry keys holding one sub-key per installed GOG game.</summary>
    public static IReadOnlyList<string> GamesKeys { get; } =
    [
        @"SOFTWARE\WOW6432Node\GOG.com\Games",
        @"SOFTWARE\GOG.com\Games",
    ];

    // Only these values are ever read.
    private static readonly string[] ValueNames = ["gameID", "gameName"];

    private readonly IRegistryReader _registry;
    private readonly ScanLog? _log;

    /// <summary>Creates the scanner.</summary>
    public GogLibraryScanner(IRegistryReader registry, ScanLog? log = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _log = log;
    }

    /// <inheritdoc />
    public string Name => "GOG Library";

    /// <inheritdoc />
    public Task<IReadOnlyList<ScannedApp>> ScanAsync(CancellationToken cancellationToken) =>
        Task.Run(() => Scan(cancellationToken), cancellationToken);

    /// <summary>Returns <see langword="true"/> for a plausible public GOG game ID (digits only).</summary>
    public static bool IsValidGameId(string? id) => id is not null && GameIdRegex().IsMatch(id);

    private IReadOnlyList<ScannedApp> Scan(CancellationToken cancellationToken)
    {
        var games = new Dictionary<string, ScannedApp>(StringComparer.Ordinal);
        var unreadable = 0;

        foreach (var gamesKey in GamesKeys)
        {
            IReadOnlyList<string> subKeys;
            try
            {
                subKeys = _registry.GetSubKeyNames(RegistryRoot.LocalMachine, gamesKey);
            }
            catch (Exception ex) when (RegistryAccess.IsAccessFailure(ex))
            {
                unreadable++;
                continue;
            }

            foreach (var subKey in subKeys)
            {
                cancellationToken.ThrowIfCancellationRequested();

                IReadOnlyDictionary<string, object> values;
                try
                {
                    values = _registry.GetValues(RegistryRoot.LocalMachine, gamesKey + "\\" + subKey, ValueNames);
                }
                catch (Exception ex) when (RegistryAccess.IsAccessFailure(ex))
                {
                    unreadable++; // skip only this game
                    continue;
                }
                var id = (values.TryGetValue("gameID", out var rawId) ? rawId as string : null)?.Trim() ?? subKey.Trim();
                var name = (values.TryGetValue("gameName", out var rawName) ? rawName as string : null)?.Trim();

                if (!IsValidGameId(id) || string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                games.TryAdd(id, new ScannedApp
                {
                    DisplayName = name,
                    Publisher = GogPublisher,
                    Type = AppItemType.Game,
                    Source = ScanSource.Gog,
                    GogGameId = id,
                });
            }
        }

        _log?.Info($"GOG: {games.Count} game(s) found");
        if (unreadable > 0)
        {
            _log?.Warning($"GOG: {unreadable} unreadable registry entr{(unreadable == 1 ? "y" : "ies")} skipped");
        }

        return games.Values.ToList();
    }

    [GeneratedRegex(@"^\d{1,20}$", RegexOptions.CultureInvariant)]
    private static partial Regex GameIdRegex();
}
