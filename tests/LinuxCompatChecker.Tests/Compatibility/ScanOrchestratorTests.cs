using System.Collections.Concurrent;
using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Data;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Scanning;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Compatibility;

public sealed class ScanOrchestratorTests
{
    // The embedded database plus a trap entry named like a Steam game: platform games must never resolve from it.
    private static readonly LocalAppDatabaseResolver Database = new(AppDatabase.LoadEmbedded().Append(new AppDatabaseEntry
    {
        Id = "zz-pending-game",
        Name = "Pending Game",
        Aliases = ["Pending Game"],
        Status = CompatibilityStatus.None,
    }));

    private sealed class FakeProtonDb(Func<int, ProtonDbSummary> respond) : IProtonDbClient
    {
        public ConcurrentQueue<int> Requested { get; } = new();

        public static FakeProtonDb Tiers(Dictionary<int, string> tiers) => new(id =>
            tiers.TryGetValue(id, out var tier)
                ? new ProtonDbSummary(id, LookupOutcome.Found, tier, ProtonDbClient.MapTier(tier))
                : new ProtonDbSummary(id, LookupOutcome.NotFound, null, CompatibilityStatus.Unknown));

        public static FakeProtonDb Offline() =>
            new(id => new ProtonDbSummary(id, LookupOutcome.Unavailable, null, CompatibilityStatus.Unknown, "network error"));

        public async Task<ProtonDbSummary> GetSummaryAsync(int appId, CancellationToken cancellationToken)
        {
            Requested.Enqueue(appId);
            await Task.Yield();
            return respond(appId);
        }
    }

    private sealed class FakeAntiCheat(AntiCheatDataset dataset) : IAntiCheatClient
    {
        public int Calls { get; private set; }

        public Task<AntiCheatDataset> LoadDatasetAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(dataset);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static (ScanLog Log, List<ScanLogEvent> Events) NewLog()
    {
        var log = new ScanLog();
        var events = new List<ScanLogEvent>();
        log.EventLogged += (_, e) => { lock (events) { events.Add(e); } };
        return (log, events);
    }

    private static IAppScanner RegistryScanner() => StubScanner.Returning(
        "Windows Registry",
        Apps.Registry("Google Chrome", "Google LLC"),
        Apps.Registry("Microsoft Visual Studio Code (User)"),
        Apps.Registry("Some Obscure Tool 1.2"),
        Apps.Registry("ELDEN RING", "FromSoftware Inc."));

    private static IAppScanner SteamScanner() => StubScanner.Returning(
        "Steam Library",
        Apps.Steam(1245620, "ELDEN RING"),
        Apps.Steam(578080, "PUBG: BATTLEGROUNDS"),
        Apps.Steam(1172470, "Apex Legends"),
        Apps.Steam(413150, "Stardew Valley"),
        Apps.Steam(999001, "Brand New Game"),
        Apps.Steam(431960, "Pending Game"));

    private static FakeProtonDb OnlineProtonDb() => FakeProtonDb.Tiers(new()
    {
        [1245620] = "gold",
        [578080] = "gold",
        [1172470] = "platinum",
        [413150] = "native",
        [431960] = "pending",
    });

    [Fact]
    public async Task Resolves_apps_via_local_db_and_games_via_protondb_with_anticheat()
    {
        var (log, _) = NewLog();
        var antiCheat = new FakeAntiCheat(AntiCheatDataset.Parse(AntiCheatClientTests.GamesJson));
        var orchestrator = new ScanOrchestrator([RegistryScanner(), SteamScanner()], Database, OnlineProtonDb(), antiCheat, log);

        var results = (await orchestrator.RunAsync()).ToDictionary(r => r.App.DisplayName);

        Assert.Equal(9, results.Count); // registry ELDEN RING merged into the Steam entry
        Assert.Equal(1, antiCheat.Calls);

        Assert.Equal(CompatibilityStatus.Full, results["Google Chrome"].Status);
        Assert.Equal("google-chrome", results["Google Chrome"].MatchedEntryId);
        Assert.Equal(CompatibilityStatus.Full, results["Microsoft Visual Studio Code (User)"].Status);
        Assert.Equal(CompatibilityStatus.Unknown, results["Some Obscure Tool 1.2"].Status);

        var elden = results["ELDEN RING"];
        Assert.Equal(CompatibilityStatus.Full, elden.Status);
        Assert.Equal(1245620, elden.App.SteamAppId);
        Assert.Equal("FromSoftware Inc.", elden.App.Publisher);
        Assert.Equal("ProtonDB: Gold; Anti-Cheat: Supported (Easy Anti-Cheat)", elden.Notes);
        Assert.Equal("https://www.protondb.com/app/1245620", elden.SourceUrl);
        Assert.Equal(AntiCheatStatus.Supported, elden.AntiCheat?.Status);

        var pubg = results["PUBG: BATTLEGROUNDS"];
        Assert.Equal(CompatibilityStatus.None, pubg.Status); // Denied overrides ProtonDB Gold
        Assert.StartsWith("Anti-Cheat Blocked (BattlEye)", pubg.Notes, StringComparison.Ordinal);
        Assert.Equal("https://areweanticheatyet.com/", pubg.SourceUrl);

        Assert.Equal(CompatibilityStatus.None, results["Apex Legends"].Status); // Broken overrides Platinum
        Assert.Equal("ProtonDB: Native", results["Stardew Valley"].Notes);

        var brandNew = results["Brand New Game"];
        Assert.Equal(CompatibilityStatus.Unknown, brandNew.Status);
        Assert.Equal("ProtonDB: no reports yet", brandNew.Notes);

        // ProtonDB "pending" stays Unknown: Steam games never fall back to the community database.
        var pending = results["Pending Game"];
        Assert.Equal(CompatibilityStatus.Unknown, pending.Status);
        Assert.Null(pending.MatchedEntryId);
        Assert.Equal(CompatibilitySources.ProtonDb, pending.SourceName);
    }

    [Fact]
    public async Task Results_are_sorted_by_display_name()
    {
        var orchestrator = new ScanOrchestrator([RegistryScanner(), SteamScanner()], Database, OnlineProtonDb(), null);
        var names = (await orchestrator.RunAsync()).Select(r => r.App.DisplayName).ToList();

        Assert.Equal(names.Order(StringComparer.CurrentCultureIgnoreCase), names);
    }

    [Fact]
    public async Task Offline_falls_back_gracefully_and_logs_warnings()
    {
        var (log, events) = NewLog();
        var protonDb = new ProtonDbClient(FakeHttpHandler.Throws(new HttpRequestException("No such host is known.")));
        var antiCheat = new AntiCheatClient(FakeHttpHandler.Throws(new HttpRequestException("No such host is known.")));
        var orchestrator = new ScanOrchestrator([RegistryScanner(), SteamScanner()], Database, protonDb, antiCheat, log);

        var results = (await orchestrator.RunAsync()).ToDictionary(r => r.App.DisplayName);

        // Local database matching still works 100% offline for desktop apps.
        Assert.Equal(CompatibilityStatus.Full, results["Google Chrome"].Status);

        // Unresolvable games become Unknown with a clear note (never the community database).
        foreach (var name in new[] { "ELDEN RING", "PUBG: BATTLEGROUNDS", "Stardew Valley", "Brand New Game", "Pending Game" })
        {
            Assert.Equal(CompatibilityStatus.Unknown, results[name].Status);
            Assert.Equal(CompatibilitySources.LookupUnavailableNote, results[name].Notes);
        }

        Assert.Contains(events, e => e.Category == ScanLogCategory.Warning && e.Message.Contains("AreWeAntiCheatYet", StringComparison.Ordinal));
        Assert.Contains(events, e => e.Category == ScanLogCategory.Warning && e.Message.Contains("ProtonDB", StringComparison.Ordinal));
        Assert.Contains(events, e => e.Category == ScanLogCategory.Success);
        Assert.DoesNotContain(events, e => e.Category == ScanLogCategory.Error);
    }

    [Fact]
    public async Task Offline_mode_makes_no_online_requests_and_uses_local_database()
    {
        var (log, events) = NewLog();
        var protonDb = OnlineProtonDb();
        var antiCheat = new FakeAntiCheat(AntiCheatDataset.Parse(AntiCheatClientTests.GamesJson));
        var orchestrator = new ScanOrchestrator([RegistryScanner(), SteamScanner()], Database, protonDb, antiCheat, log);

        var results = (await orchestrator.RunAsync(new ScanOptions { OfflineMode = true }, null, CancellationToken.None))
            .ToDictionary(r => r.App.DisplayName);

        Assert.Empty(protonDb.Requested);
        Assert.Equal(0, antiCheat.Calls);
        Assert.Equal(CompatibilityStatus.Full, results["Google Chrome"].Status);
        Assert.Equal(CompatibilityStatus.Unknown, results["Pending Game"].Status);
        Assert.Null(results["Pending Game"].MatchedEntryId);
        Assert.Equal(CompatibilitySources.LookupUnavailableNote, results["ELDEN RING"].Notes);
        Assert.Null(results["PUBG: BATTLEGROUNDS"].AntiCheat);
        Assert.Contains(events, e => e.Message.StartsWith("Offline mode", StringComparison.Ordinal));
        Assert.DoesNotContain(events, e => e.Category == ScanLogCategory.Warning);
    }

    [Fact]
    public async Task Timeouts_fall_back_to_unknown()
    {
        var protonDb = new ProtonDbClient(FakeHttpHandler.Hangs(), timeout: TimeSpan.FromMilliseconds(50));
        var orchestrator = new ScanOrchestrator([StubScanner.Returning("Steam", Apps.Steam(1, "Slow Game"))], Database, protonDb, null);

        var result = Assert.Single(await orchestrator.RunAsync());

        Assert.Equal(CompatibilityStatus.Unknown, result.Status);
        Assert.Equal(CompatibilitySources.LookupUnavailableNote, result.Notes);
    }

    [Fact]
    public async Task Consecutive_failures_trip_offline_mode_and_skip_remaining_lookups()
    {
        var (log, events) = NewLog();
        var protonDb = FakeProtonDb.Offline();
        var games = Enumerable.Range(1, 60).Select(i => Apps.Steam(i, $"Game {i:000}")).ToArray();
        var orchestrator = new ScanOrchestrator([StubScanner.Returning("Steam", games)], Database, protonDb, null, log);

        var results = await orchestrator.RunAsync();

        Assert.Equal(60, results.Count);
        Assert.All(results, r => Assert.Equal(CompatibilityStatus.Unknown, r.Status));
        Assert.InRange(protonDb.Requested.Count, ScanOrchestrator.OfflineFailureThreshold, ScanOrchestrator.OfflineFailureThreshold + ProtonDbClient.DefaultMaxConcurrency);
        Assert.Single(events, e => e.Message.Contains("unreachable", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Reports_structured_progress_through_all_phases()
    {
        var progress = new CollectingProgress<ScanProgress>();
        var antiCheat = new FakeAntiCheat(AntiCheatDataset.Parse(AntiCheatClientTests.GamesJson));
        var orchestrator = new ScanOrchestrator([RegistryScanner(), SteamScanner()], Database, OnlineProtonDb(), antiCheat);

        var results = await orchestrator.RunAsync(progress);
        var reports = progress.Items;

        var phases = reports.Select(r => r.Phase).Distinct().ToList();
        Assert.Equal([ScanPhase.Scanning, ScanPhase.Deduplicating, ScanPhase.LoadingAntiCheatData, ScanPhase.Resolving, ScanPhase.Completed], phases);
        Assert.Equal(phases.Order(), phases);

        var resolved = reports.Where(r => r.Phase == ScanPhase.Resolving && r.Completed > 0).Select(r => r.Completed).Order();
        Assert.Equal(Enumerable.Range(1, results.Count), resolved);
        Assert.All(reports.Where(r => r.Phase == ScanPhase.Resolving), r => Assert.Equal(results.Count, r.Total));

        var last = reports[^1];
        Assert.Equal(ScanPhase.Completed, last.Phase);
        Assert.Equal(1.0, last.Fraction);
        Assert.All(reports, r => Assert.False(string.IsNullOrWhiteSpace(r.Message)));
    }

    [Fact]
    public async Task Emits_timestamped_log_events()
    {
        var log = new ScanLog(new FixedTimeProvider(new DateTimeOffset(2026, 12, 2, 13, 45, 9, TimeSpan.Zero)));
        var events = new List<ScanLogEvent>();
        log.EventLogged += (_, e) => { lock (events) { events.Add(e); } };
        var orchestrator = new ScanOrchestrator([RegistryScanner()], Database, null, null, log);

        await orchestrator.RunAsync();

        Assert.Equal("Scan started", events[0].Message);
        Assert.Equal(ScanLogCategory.Success, events[^1].Category);
        Assert.Contains("FULL 2", events[^1].Message, StringComparison.Ordinal);
        Assert.All(events, e => Assert.Equal("13:45:09", e.TimeText));
        Assert.Equal("SUCCESS", events[^1].CategoryText);
    }

    [Fact]
    public async Task A_failing_scanner_is_logged_and_the_scan_continues()
    {
        var (log, events) = NewLog();
        var failing = StubScanner.Failing("Broken Scanner", new UnauthorizedAccessException(@"Access to the path 'C:\Users\jdoe\secret' is denied."));
        var orchestrator = new ScanOrchestrator([failing, RegistryScanner()], Database, null, null, log);

        var results = await orchestrator.RunAsync();

        Assert.Equal(4, results.Count);
        var error = Assert.Single(events, e => e.Category == ScanLogCategory.Error);
        Assert.Contains("Broken Scanner", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("jdoe", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Games_without_online_clients_are_unknown_and_never_use_the_community_database()
    {
        var orchestrator = new ScanOrchestrator([SteamScanner()], Database, null, null);
        var results = (await orchestrator.RunAsync()).ToDictionary(r => r.App.DisplayName);

        Assert.All(results.Values, r =>
        {
            Assert.Equal(CompatibilityStatus.Unknown, r.Status);
            Assert.Equal(CompatibilitySources.LookupUnavailableNote, r.Notes);
            Assert.Null(r.MatchedEntryId);
        });
    }

    [Fact]
    public async Task Cancellation_propagates_and_is_logged()
    {
        var (log, events) = NewLog();
        using var cts = new CancellationTokenSource();
        var scanner = new StubScanner("Slow", async ct =>
        {
            await cts.CancelAsync();
            ct.ThrowIfCancellationRequested();
            return [];
        });
        var orchestrator = new ScanOrchestrator([scanner], Database, null, null, log);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => orchestrator.RunAsync(cancellationToken: cts.Token));
        Assert.Contains(events, e => e.Category == ScanLogCategory.Warning && e.Message == "Scan cancelled");
    }

    [Theory]
    [InlineData(AntiCheatStatus.Broken, CompatibilityStatus.None)]
    [InlineData(AntiCheatStatus.Denied, CompatibilityStatus.None)]
    [InlineData(AntiCheatStatus.Supported, CompatibilityStatus.Full)]
    [InlineData(AntiCheatStatus.Running, CompatibilityStatus.Full)]
    [InlineData(AntiCheatStatus.Planned, CompatibilityStatus.Full)]
    public void Anti_cheat_override_rules(AntiCheatStatus antiCheatStatus, CompatibilityStatus expected)
    {
        var gold = new CompatibilityResult
        {
            App = Apps.Steam(1, "Game"),
            Status = CompatibilityStatus.Full,
            Notes = "ProtonDB: Gold",
            SourceName = CompatibilitySources.ProtonDb,
            SourceUrl = CompatibilitySources.ProtonDbAppUrl(1),
        };
        var info = new AntiCheatInfo("Game", antiCheatStatus, ["BattlEye", "Vanguard"], 1, null);

        var result = ScanOrchestrator.ApplyAntiCheat(gold, info);

        Assert.Equal(expected, result.Status);
        Assert.Same(info, result.AntiCheat);
        if (expected == CompatibilityStatus.None)
        {
            Assert.Equal("Anti-Cheat Blocked (BattlEye / Vanguard); ProtonDB: Gold", result.Notes);
            Assert.Equal(CompatibilitySources.AreWeAntiCheatYetUrl, result.SourceUrl);
        }
        else
        {
            Assert.Equal($"ProtonDB: Gold; Anti-Cheat: {antiCheatStatus} (BattlEye / Vanguard)", result.Notes);
            Assert.Equal(CompatibilitySources.ProtonDbAppUrl(1), result.SourceUrl);
        }
    }
}
