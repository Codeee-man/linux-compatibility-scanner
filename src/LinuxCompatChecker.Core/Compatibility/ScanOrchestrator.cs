using LinuxCompatChecker.Core.Compatibility.External;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Scanning;

namespace LinuxCompatChecker.Core.Compatibility;

/// <summary>
/// Runs a full scan: all <see cref="IAppScanner"/>s → deduplication → compatibility resolution.
/// Store games (Steam, GOG, Epic Games) are verified ONLY through their platforms and game datasets — never through
/// the community database (<c>data/apps-db.json</c>), which covers desktop applications and launchers only:
/// <list type="bullet">
/// <item>Steam games: AreWeAntiCheatYet (Steam AppID / title) + ProtonDB → Unknown.</item>
/// <item>GOG games: AreWeAntiCheatYet (title) + GOG catalog → Unknown.</item>
/// <item>Epic games: AreWeAntiCheatYet (<c>storeIds.epic</c> namespace / title) → Unknown with a platform note.</item>
/// <item>Desktop applications: external catalogs (Flathub verified) → community database → AreWeAntiCheatYet title
/// fallback (standalone launcher games such as Riot, Battle.net, EA app or Ubisoft titles found only in the registry;
/// <c>Broken</c>/<c>Denied</c> → None, <c>Supported</c>/<c>Running</c> → Unknown with a note) → Unknown.</item>
/// </list>
/// AreWeAntiCheatYet <c>Broken</c>/<c>Denied</c> always forces <see cref="CompatibilityStatus.None"/> for games.
/// Online failures never abort the scan: unresolved items become <see cref="CompatibilityStatus.Unknown"/> with
/// <see cref="CompatibilitySources.LookupUnavailableNote"/>, and a warning is logged. Offline mode resolves desktop
/// applications from the community database only and makes no request at all. After <see cref="OfflineFailureThreshold"/> consecutive failures a per-item source is skipped.
/// Privacy: per-item requests carry only public numeric store IDs; catalogs are downloaded in bulk and matched locally.
/// </summary>
public sealed class ScanOrchestrator
{
    /// <summary>Consecutive unavailable lookups after which a per-item source is treated as offline for the scan.</summary>
    public const int OfflineFailureThreshold = 5;

    /// <summary>Maximum concurrent per-item game lookups.</summary>
    public const int MaxConcurrentGameLookups = 5;

    private readonly IReadOnlyList<IAppScanner> _scanners;
    private readonly LocalAppDatabaseResolver _localDatabase;
    private readonly IProtonDbClient? _protonDb;
    private readonly IAntiCheatClient? _antiCheat;
    private readonly IGogCatalogClient? _gogCatalog;
    private readonly IReadOnlyList<IExternalAppCompatibilitySource> _appSources;

    /// <summary>Creates the orchestrator.</summary>
    /// <param name="scanners">Scanners to run, in order.</param>
    /// <param name="localDatabase">Community database resolver (secondary / offline source).</param>
    /// <param name="protonDb">ProtonDB client, or <see langword="null"/> to disable Steam lookups.</param>
    /// <param name="antiCheat">AreWeAntiCheatYet client, or <see langword="null"/> to disable anti-cheat checks.</param>
    /// <param name="log">Log sink shared with the UI.</param>
    /// <param name="gogCatalog">GOG catalog client, or <see langword="null"/> to disable GOG lookups.</param>
    /// <param name="appSources">External desktop-app catalogs consulted before the community database, in order.</param>
    public ScanOrchestrator(
        IEnumerable<IAppScanner> scanners,
        LocalAppDatabaseResolver localDatabase,
        IProtonDbClient? protonDb,
        IAntiCheatClient? antiCheat,
        ScanLog? log = null,
        IGogCatalogClient? gogCatalog = null,
        IEnumerable<IExternalAppCompatibilitySource>? appSources = null)
    {
        _scanners = scanners?.ToList() ?? throw new ArgumentNullException(nameof(scanners));
        _localDatabase = localDatabase ?? throw new ArgumentNullException(nameof(localDatabase));
        _protonDb = protonDb;
        _antiCheat = antiCheat;
        _gogCatalog = gogCatalog;
        _appSources = appSources?.ToList() ?? [];
        Log = log ?? new ScanLog();
    }

    /// <summary>Log sink receiving <see cref="ScanLogEvent"/>s for the LOG drawer.</summary>
    public ScanLog Log { get; }

    /// <summary>Runs a scan with default (online) options. Only caller cancellation throws.</summary>
    public Task<IReadOnlyList<CompatibilityResult>> RunAsync(IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default) =>
        RunAsync(ScanOptions.Default, progress, cancellationToken);

    /// <summary>
    /// Runs a scan. With <see cref="ScanOptions.OfflineMode"/> no network request is made and only the community
    /// database is used. Only caller cancellation throws (<see cref="OperationCanceledException"/>).
    /// </summary>
    public async Task<IReadOnlyList<CompatibilityResult>> RunAsync(ScanOptions options, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var online = !options.OfflineMode;

        try
        {
            Log.Info("Scan started");
            if (!online)
            {
                Log.Info("Offline mode: community database for desktop apps only; no ProtonDB, GOG, Flathub or anti-cheat requests");
            }

            var scanned = await RunScannersAsync(progress, cancellationToken).ConfigureAwait(false);

            progress?.Report(new ScanProgress(ScanPhase.Deduplicating, 0, scanned.Count, "Merging duplicates"));
            var apps = ScanResultDeduplicator.Deduplicate(scanned);
            Log.Info($"{apps.Count} unique item(s) after deduplication ({scanned.Count - apps.Count} duplicate(s) merged)");

            var gameCount = apps.Count(a => a.HasStoreId);
            var desktopCount = apps.Count - gameCount;

            // The one bulk AreWeAntiCheatYet download serves store games and the registry-entry title fallback.
            var antiCheatData = await LoadAntiCheatDataAsync(online ? _antiCheat : null, apps.Count, progress, cancellationToken).ConfigureAwait(false);
            var catalogs = await LoadCatalogsAsync(online ? _appSources : [], desktopCount, progress, cancellationToken).ConfigureAwait(false);

            var context = new ResolveContext(
                online,
                online ? _protonDb : null,
                online ? _gogCatalog : null,
                antiCheatData,
                catalogs,
                new OfflineTracker(this, CompatibilitySources.ProtonDb),
                new OfflineTracker(this, CompatibilitySources.GogCatalog));

            var results = await ResolveAllAsync(apps, context, progress, cancellationToken).ConfigureAwait(false);

            var ordered = results
                .OrderBy(r => r.App.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            Log.Info($"Resolved by source: {SummarizeSources(ordered)}");
            Log.Success($"Scan complete: {ordered.Count} item(s) | {Summarize(ordered)}");
            progress?.Report(new ScanProgress(ScanPhase.Completed, ordered.Count, ordered.Count, "Scan complete"));
            return ordered;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Log.Warning("Scan cancelled");
            throw;
        }
    }

    /// <summary>
    /// Applies AreWeAntiCheatYet data: <c>Broken</c>/<c>Denied</c> force <see cref="CompatibilityStatus.None"/>;
    /// any other status keeps the verdict and appends an anti-cheat note.
    /// </summary>
    public static CompatibilityResult ApplyAntiCheat(CompatibilityResult result, AntiCheatInfo? antiCheat)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (antiCheat is null)
        {
            return result;
        }

        var products = antiCheat.AntiCheats.Count > 0 ? $" ({antiCheat.AntiCheatList})" : string.Empty;
        if (antiCheat.IsBlocking)
        {
            return result with
            {
                Status = CompatibilityStatus.None,
                Notes = Join($"Anti-Cheat Blocked{products}", result.Notes),
                SourceName = CompatibilitySources.AreWeAntiCheatYet,
                SourceUrl = CompatibilitySources.AreWeAntiCheatYetUrl,
                AntiCheat = antiCheat,
            };
        }

        return result with
        {
            Notes = Join(result.Notes, $"Anti-Cheat: {antiCheat.Status}{products}"),
            AntiCheat = antiCheat,
        };
    }

    // ------------------------------------------------------------------ phases

    private async Task<List<ScannedApp>> RunScannersAsync(IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        var all = new List<ScannedApp>();
        for (var i = 0; i < _scanners.Count; i++)
        {
            var scanner = _scanners[i];
            progress?.Report(new ScanProgress(ScanPhase.Scanning, i, _scanners.Count, $"Scanning {scanner.Name}"));
            try
            {
                var found = await scanner.ScanAsync(cancellationToken).ConfigureAwait(false);
                all.AddRange(found);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Only the exception type is logged: messages can contain local paths.
                Log.Error($"{scanner.Name}: scanner failed ({ex.GetType().Name}); continuing with remaining sources");
            }
        }

        progress?.Report(new ScanProgress(ScanPhase.Scanning, _scanners.Count, _scanners.Count, $"{all.Count} item(s) found"));
        return all;
    }

    private async Task<AntiCheatDataset> LoadAntiCheatDataAsync(IAntiCheatClient? antiCheat, int itemCount, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        if (itemCount == 0 || antiCheat is null)
        {
            return AntiCheatDataset.FromGames([]);
        }

        progress?.Report(new ScanProgress(ScanPhase.LoadingAntiCheatData, 0, 1, "Loading anti-cheat data"));
        var dataset = await antiCheat.LoadDatasetAsync(cancellationToken).ConfigureAwait(false);
        if (dataset.IsAvailable)
        {
            Log.Info($"{CompatibilitySources.AreWeAntiCheatYet}: data for {dataset.Games.Count} games loaded");
        }
        else
        {
            Log.Warning($"{CompatibilitySources.AreWeAntiCheatYet}: dataset unavailable ({dataset.UnavailableReason}); anti-cheat checks skipped");
        }

        progress?.Report(new ScanProgress(ScanPhase.LoadingAntiCheatData, 1, 1, "Anti-cheat data ready"));
        return dataset;
    }

    private async Task<IReadOnlyList<IExternalAppCatalog>> LoadCatalogsAsync(
        IReadOnlyList<IExternalAppCompatibilitySource> sources,
        int desktopCount,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (desktopCount == 0 || sources.Count == 0)
        {
            return [];
        }

        var catalogs = new List<IExternalAppCatalog>();
        for (var i = 0; i < sources.Count; i++)
        {
            var source = sources[i];
            progress?.Report(new ScanProgress(ScanPhase.LoadingCatalogs, i, sources.Count, $"Loading {source.Name} catalog"));
            var catalog = await source.LoadCatalogAsync(cancellationToken).ConfigureAwait(false);
            if (catalog.IsAvailable)
            {
                Log.Info($"{catalog.SourceName}: {catalog.EntryCount} verified desktop app(s) loaded");
                catalogs.Add(catalog);
            }
            else
            {
                Log.Warning($"{source.Name}: catalog unavailable ({catalog.UnavailableReason}); using the community database");
            }
        }

        progress?.Report(new ScanProgress(ScanPhase.LoadingCatalogs, sources.Count, sources.Count, "Catalogs ready"));
        return catalogs;
    }

    private async Task<IReadOnlyList<CompatibilityResult>> ResolveAllAsync(
        IReadOnlyList<ScannedApp> apps,
        ResolveContext context,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var total = apps.Count;
        var completed = 0;

        void Report(ScannedApp app)
        {
            var done = Interlocked.Increment(ref completed);
            progress?.Report(new ScanProgress(ScanPhase.Resolving, done, total, $"Checked {app.DisplayName}"));
        }

        progress?.Report(new ScanProgress(ScanPhase.Resolving, 0, total, "Checking compatibility"));

        var results = new CompatibilityResult[total];
        var gameIndexes = new List<int>();
        for (var i = 0; i < total; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (apps[i] is { SteamAppId: null, GogGameId: null, EpicAppName: not null } epicGame)
            {
                // Epic games need no per-item request: AreWeAntiCheatYet is matched locally.
                results[i] = ApplyAntiCheat(ResolveEpicGame(epicGame, context), FindAntiCheat(epicGame, context));
                Report(epicGame);
            }
            else if (apps[i].HasStoreId)
            {
                gameIndexes.Add(i);
            }
            else
            {
                results[i] = ResolveDesktopApp(apps[i], context);
                Report(apps[i]);
            }
        }

        // Bounded parallelism keeps the offline trackers meaningful: each lookup starts only after earlier ones
        // had a chance to trip them.
        var options = new ParallelOptions { MaxDegreeOfParallelism = MaxConcurrentGameLookups, CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(gameIndexes, options, async (index, ct) =>
        {
            var app = apps[index];
            var resolved = app.SteamAppId is not null
                ? await ResolveSteamGameAsync(app, context, ct).ConfigureAwait(false)
                : await ResolveGogGameAsync(app, context, ct).ConfigureAwait(false);
            results[index] = ApplyAntiCheat(resolved, FindAntiCheat(app, context));
            Report(app);
        }).ConfigureAwait(false);

        return results;
    }

    // ------------------------------------------------------------------ per-item resolution

    private CompatibilityResult ResolveDesktopApp(ScannedApp app, ResolveContext context)
    {
        foreach (var catalog in context.Catalogs)
        {
            if (catalog.TryResolve(app) is { } external)
            {
                return external;
            }
        }

        if (_localDatabase.TryResolve(app) is { } local)
        {
            return local;
        }

        return ResolveByAntiCheatTitle(app, context) ?? _localDatabase.Resolve(app);
    }

    /// <summary>
    /// Last-resort check for registry items that neither Flathub nor the community database know: standalone games
    /// installed by their own launchers (Riot Client, Battle.net, EA app, Ubisoft Connect) appear only in the registry.
    /// Uses the already-loaded AreWeAntiCheatYet dataset (no extra request) with a guarded exact-title match.
    /// </summary>
    private static CompatibilityResult? ResolveByAntiCheatTitle(ScannedApp app, ResolveContext context)
    {
        if (!context.Online || !context.AntiCheatData.IsAvailable
            || context.AntiCheatData.FindByDistinctiveTitle(app.DisplayName) is not { } antiCheat)
        {
            return null;
        }

        var game = app with { Type = AppItemType.Game };
        if (antiCheat.IsBlocking)
        {
            // ApplyAntiCheat sets None, "Anti-Cheat Blocked (...)", AreWeAntiCheatYet and its URL.
            return ApplyAntiCheat(
                new CompatibilityResult { App = game, Status = CompatibilityStatus.Unknown, Notes = string.Empty },
                antiCheat);
        }

        return antiCheat.Status is AntiCheatStatus.Supported or AntiCheatStatus.Running
            ? new CompatibilityResult
            {
                App = game,
                Status = CompatibilityStatus.Unknown,
                Notes = antiCheat.AntiCheats.Count > 0
                    ? $"{CompatibilitySources.AntiCheatSupportedNote}; Anti-Cheat: {antiCheat.Status} ({antiCheat.AntiCheatList})"
                    : CompatibilitySources.AntiCheatSupportedNote,
                SourceName = CompatibilitySources.AreWeAntiCheatYet,
                SourceUrl = CompatibilitySources.AreWeAntiCheatYetUrl,
                AntiCheat = antiCheat,
            }
            : null;
    }

    private async Task<CompatibilityResult> ResolveSteamGameAsync(ScannedApp game, ResolveContext context, CancellationToken cancellationToken)
    {
        var appId = game.SteamAppId!.Value;
        ProtonDbSummary? summary = null;

        if (context.ProtonDb is not null && !context.ProtonDbOffline.IsOffline)
        {
            summary = await context.ProtonDb.GetSummaryAsync(appId, cancellationToken).ConfigureAwait(false);
            context.ProtonDbOffline.Record(summary.Outcome);
            if (summary.Outcome == LookupOutcome.Unavailable && !context.ProtonDbOffline.IsOffline)
            {
                Log.Warning($"{CompatibilitySources.ProtonDb}: lookup unavailable for '{game.DisplayName}' ({summary.FailureReason})");
            }
        }

        if (summary is { Outcome: LookupOutcome.Found } && summary.Status != CompatibilityStatus.Unknown)
        {
            return new CompatibilityResult
            {
                App = game,
                Status = summary.Status,
                Notes = $"{CompatibilitySources.ProtonDb}: {summary.TierDisplay}",
                SourceName = CompatibilitySources.ProtonDb,
                SourceUrl = CompatibilitySources.ProtonDbAppUrl(appId),
            };
        }

        // Platform games never fall back to the community database.
        return new CompatibilityResult
        {
            App = game,
            Status = CompatibilityStatus.Unknown,
            Notes = summary is null || summary.Outcome == LookupOutcome.Unavailable
                ? CompatibilitySources.LookupUnavailableNote
                : summary.TierDisplay is { } tier ? $"{CompatibilitySources.ProtonDb}: {tier}" : $"{CompatibilitySources.ProtonDb}: no reports yet",
            SourceName = CompatibilitySources.ProtonDb,
            SourceUrl = CompatibilitySources.ProtonDbAppUrl(appId),
        };
    }

    private async Task<CompatibilityResult> ResolveGogGameAsync(ScannedApp game, ResolveContext context, CancellationToken cancellationToken)
    {
        GogProductLookup? lookup = null;

        if (context.GogCatalog is not null && !context.GogOffline.IsOffline)
        {
            lookup = await context.GogCatalog.GetProductAsync(game.GogGameId!, cancellationToken).ConfigureAwait(false);
            context.GogOffline.Record(lookup.Outcome);
            if (lookup.Outcome == LookupOutcome.Unavailable && !context.GogOffline.IsOffline)
            {
                Log.Warning($"{CompatibilitySources.GogCatalog}: lookup unavailable for '{game.DisplayName}' ({lookup.FailureReason})");
            }
        }

        if (lookup is { Outcome: LookupOutcome.Found, HasNativeLinuxBuild: true })
        {
            return new CompatibilityResult
            {
                App = game,
                Status = CompatibilityStatus.Full,
                Notes = CompatibilitySources.GogNativeLinuxNote,
                SourceName = CompatibilitySources.GogCatalog,
                SourceUrl = lookup.StoreUrl ?? CompatibilitySources.GogStoreUrl,
            };
        }

        // Platform games never fall back to the community database.
        return lookup is { Outcome: LookupOutcome.Found }
            ? new CompatibilityResult
            {
                App = game,
                Status = CompatibilityStatus.Unknown,
                Notes = CompatibilitySources.GogWindowsOnlyNote,
                SourceName = CompatibilitySources.GogCatalog,
                SourceUrl = lookup.StoreUrl ?? CompatibilitySources.GogStoreUrl,
            }
            : new CompatibilityResult
            {
                App = game,
                Status = CompatibilityStatus.Unknown,
                Notes = lookup is { Outcome: LookupOutcome.NotFound } ? "Not listed in the GOG catalog" : CompatibilitySources.LookupUnavailableNote,
                SourceName = CompatibilitySources.GogCatalog,
            };
    }

    private static CompatibilityResult ResolveEpicGame(ScannedApp game, ResolveContext context)
    {
        if (!context.Online || !context.AntiCheatData.IsAvailable)
        {
            return new CompatibilityResult
            {
                App = game,
                Status = CompatibilityStatus.Unknown,
                Notes = CompatibilitySources.LookupUnavailableNote,
                SourceName = CompatibilitySources.EpicGames,
            };
        }

        // Blocking anti-cheat (Broken/Denied) is applied afterwards by ApplyAntiCheat and forces None.
        var antiCheat = FindAntiCheat(game, context);
        return antiCheat is null
            ? new CompatibilityResult
            {
                App = game,
                Status = CompatibilityStatus.Unknown,
                Notes = CompatibilitySources.EpicWindowsReleaseNote,
                SourceName = CompatibilitySources.EpicGames,
            }
            : new CompatibilityResult
            {
                App = game,
                Status = CompatibilityStatus.Unknown,
                Notes = antiCheat.Status is AntiCheatStatus.Supported or AntiCheatStatus.Running
                    ? CompatibilitySources.EpicAntiCheatSupportedNote
                    : CompatibilitySources.EpicWindowsReleaseNote,
                SourceName = CompatibilitySources.AreWeAntiCheatYet,
                SourceUrl = CompatibilitySources.AreWeAntiCheatYetUrl,
            };
    }

    // ------------------------------------------------------------------ helpers

    private static AntiCheatInfo? FindAntiCheat(ScannedApp app, ResolveContext context) =>
        context.AntiCheatData.Find(app.SteamAppId, app.EpicCatalogNamespace, app.DisplayName);

    private static string Join(string first, string second) =>
        string.IsNullOrWhiteSpace(first) ? second
        : string.IsNullOrWhiteSpace(second) ? first
        : $"{first}; {second}";

    private static string Summarize(IReadOnlyList<CompatibilityResult> results) =>
        string.Join(" ", Enum.GetValues<CompatibilityStatus>()
            .Where(s => s != CompatibilityStatus.Unknown)
            .Append(CompatibilityStatus.Unknown)
            .Select(s => $"{s.ToString().ToUpperInvariant()} {results.Count(r => r.Status == s)}"));

    private static string SummarizeSources(IReadOnlyList<CompatibilityResult> results)
    {
        var resolved = results
            .Where(r => r.Status != CompatibilityStatus.Unknown)
            .GroupBy(r => string.IsNullOrEmpty(r.SourceName) ? "other" : r.SourceName)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => $"{g.Key} {g.Count()}")
            .Append($"unresolved {results.Count(r => r.Status == CompatibilityStatus.Unknown)}");
        return string.Join(", ", resolved);
    }

    private sealed record ResolveContext(
        bool Online,
        IProtonDbClient? ProtonDb,
        IGogCatalogClient? GogCatalog,
        AntiCheatDataset AntiCheatData,
        IReadOnlyList<IExternalAppCatalog> Catalogs,
        OfflineTracker ProtonDbOffline,
        OfflineTracker GogOffline);

    /// <summary>Per-source circuit breaker: trips after <see cref="OfflineFailureThreshold"/> consecutive failures.</summary>
    private sealed class OfflineTracker(ScanOrchestrator owner, string sourceName)
    {
        private int _consecutiveFailures;
        private int _offline;

        public bool IsOffline => Volatile.Read(ref _offline) == 1;

        public void Record(LookupOutcome outcome)
        {
            if (outcome != LookupOutcome.Unavailable)
            {
                Interlocked.Exchange(ref _consecutiveFailures, 0);
                return;
            }

            if (Interlocked.Increment(ref _consecutiveFailures) >= OfflineFailureThreshold
                && Interlocked.Exchange(ref _offline, 1) == 0)
            {
                owner.Log.Warning($"{sourceName}: unreachable ({CompatibilitySources.LookupUnavailableNote}); remaining online lookups skipped");
            }
        }
    }
}
