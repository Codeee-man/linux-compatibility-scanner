using System.Collections.Concurrent;
using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Compatibility.External;
using LinuxCompatChecker.Core.Data;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Scanning;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Compatibility;

/// <summary>Official/external sources first, community database as secondary fallback.</summary>
public sealed class ScanOrchestratorSourcesTests
{
    private static readonly LocalAppDatabaseResolver Database = new(AppDatabase.LoadEmbedded());

    private sealed class FakeGog(Func<string, GogProductLookup> respond) : IGogCatalogClient
    {
        public ConcurrentQueue<string> Requested { get; } = new();

        public async Task<GogProductLookup> GetProductAsync(string gameId, CancellationToken cancellationToken)
        {
            Requested.Enqueue(gameId);
            await Task.Yield();
            return respond(gameId);
        }
    }

    private sealed class FakeSource(IExternalAppCatalog catalog) : IExternalAppCompatibilitySource
    {
        public int Loads { get; private set; }

        public string Name => CompatibilitySources.FlathubVerified;

        public Task<IExternalAppCatalog> LoadCatalogAsync(CancellationToken cancellationToken)
        {
            Loads++;
            return Task.FromResult(catalog);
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

    private static FlathubCatalog FlathubFixture() => FlathubCatalog.FromComponents(
    [
        new FlathubComponent("com.obsproject.Studio", "OBS Studio", "OBS Project", null),
        new FlathubComponent("com.visualstudio.code", "Visual Studio Code", "Microsoft", null),
        new FlathubComponent("com.spotify.Client", "Spotify", "Spotify AB", "https://www.spotify.com"),
    ]);

    private static (ScanLog Log, List<ScanLogEvent> Events) NewLog()
    {
        var log = new ScanLog();
        var events = new List<ScanLogEvent>();
        log.EventLogged += (_, e) => { lock (events) { events.Add(e); } };
        return (log, events);
    }

    private static IAppScanner Desktop() => StubScanner.Returning(
        "Windows Registry",
        Apps.Registry("OBS Studio", "OBS Project"),            // Flathub verified + community DB (Full)
        Apps.Registry("Spotify", "Spotify AB"),                 // single word: needs publisher match → Flathub
        Apps.Registry("Microsoft Visual Studio Code (User)"),   // only in community DB
        Apps.Registry("Microsoft Teams", "Microsoft Corporation"), // community DB None, not on Flathub
        Apps.Registry("Some Obscure Tool"));                    // nowhere

    private static IAppScanner Gog() => StubScanner.Returning(
        "GOG Library",
        Apps.Gog("1", "Native Linux Game"),
        Apps.Gog("2", "Windows Only Game"),
        Apps.Gog("3", "Steam"),                                 // Windows-only on GOG but in community DB
        Apps.Gog("4", "Blocked Shooter"),
        Apps.Gog("5", "Unlisted Game"));

    private static FakeGog GogCatalog() => new(id => id switch
    {
        "1" => new GogProductLookup(id, LookupOutcome.Found, true, "https://www.gog.com/en/game/native_linux_game"),
        "4" => new GogProductLookup(id, LookupOutcome.Found, true, "https://www.gog.com/en/game/blocked_shooter"),
        "5" => new GogProductLookup(id, LookupOutcome.NotFound, false, null),
        _ => new GogProductLookup(id, LookupOutcome.Found, false, CompatibilitySources.GogStoreUrl),
    });

    private static AntiCheatDataset BlockedShooter() => AntiCheatDataset.FromGames(
        [new AntiCheatInfo("Blocked Shooter", AntiCheatStatus.Denied, ["BattlEye"], null, "blocked-shooter")]);

    [Fact]
    public async Task Flathub_verified_is_consulted_before_the_community_database()
    {
        var (log, events) = NewLog();
        var source = new FakeSource(FlathubFixture());
        var orchestrator = new ScanOrchestrator([Desktop()], Database, null, null, log, appSources: [source]);

        var results = (await orchestrator.RunAsync()).ToDictionary(r => r.App.DisplayName);

        Assert.Equal(1, source.Loads); // once per scan
        Assert.Equal(CompatibilitySources.FlathubVerified, results["OBS Studio"].SourceName);
        Assert.Equal("https://flathub.org/apps/com.obsproject.Studio", results["OBS Studio"].SourceUrl);
        Assert.Equal(CompatibilitySources.FlathubVerified, results["Spotify"].SourceName);
        Assert.Equal(CompatibilitySources.CommunityDatabase, results["Microsoft Visual Studio Code (User)"].SourceName);
        Assert.Equal(CompatibilityStatus.None, results["Microsoft Teams"].Status);
        Assert.Equal(CompatibilityStatus.Unknown, results["Some Obscure Tool"].Status);

        var summary = Assert.Single(events, e => e.Message.StartsWith("Resolved by source:", StringComparison.Ordinal));
        Assert.Contains("Flathub (Verified) 2", summary.Message, StringComparison.Ordinal);
        Assert.Contains("Community database 2", summary.Message, StringComparison.Ordinal);
        Assert.Contains("unresolved 1", summary.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Offline_mode_skips_flathub_and_uses_the_community_database()
    {
        var source = new FakeSource(FlathubFixture());
        var orchestrator = new ScanOrchestrator([Desktop()], Database, null, null, appSources: [source]);

        var results = (await orchestrator.RunAsync(new ScanOptions { OfflineMode = true }, null, CancellationToken.None))
            .ToDictionary(r => r.App.DisplayName);

        Assert.Equal(0, source.Loads);
        Assert.Equal(CompatibilitySources.CommunityDatabase, results["OBS Studio"].SourceName);
        Assert.Equal(CompatibilityStatus.Full, results["OBS Studio"].Status);
    }

    [Fact]
    public async Task Unavailable_catalog_logs_one_warning_and_falls_back()
    {
        var (log, events) = NewLog();
        var source = new FakeSource(FlathubCatalog.Unavailable("network error"));
        var orchestrator = new ScanOrchestrator([Desktop()], Database, null, null, log, appSources: [source]);

        var results = (await orchestrator.RunAsync()).ToDictionary(r => r.App.DisplayName);

        Assert.Equal(CompatibilitySources.CommunityDatabase, results["OBS Studio"].SourceName);
        Assert.Single(events, e => e.Category == ScanLogCategory.Warning && e.Message.Contains("Flathub", StringComparison.Ordinal));
        Assert.DoesNotContain(events, e => e.Category == ScanLogCategory.Error);
    }

    [Fact]
    public async Task Real_flathub_client_with_offline_network_falls_back_without_crashing()
    {
        using var flathub = new FlathubAppStreamClient(FakeHttpHandler.Throws(new HttpRequestException("No such host is known.")));
        var orchestrator = new ScanOrchestrator([Desktop()], Database, null, null, appSources: [flathub]);

        var results = (await orchestrator.RunAsync()).ToDictionary(r => r.App.DisplayName);

        Assert.Equal(CompatibilitySources.CommunityDatabase, results["OBS Studio"].SourceName);
    }

    [Fact]
    public async Task Real_flathub_client_with_gzipped_fixture_resolves_end_to_end()
    {
        using var flathub = new FlathubAppStreamClient(FlathubAppStreamTests.GzipHandler());
        var orchestrator = new ScanOrchestrator([Desktop()], Database, null, null, appSources: [flathub]);

        var results = (await orchestrator.RunAsync()).ToDictionary(r => r.App.DisplayName);

        Assert.Equal(CompatibilitySources.FlathubVerified, results["OBS Studio"].SourceName);
    }

    [Fact]
    public async Task Catalogs_are_not_downloaded_when_there_are_no_desktop_apps()
    {
        var source = new FakeSource(FlathubFixture());
        var orchestrator = new ScanOrchestrator([Gog()], Database, null, null, gogCatalog: GogCatalog(), appSources: [source]);

        await orchestrator.RunAsync();

        Assert.Equal(0, source.Loads);
    }

    [Fact]
    public async Task Gog_games_are_verified_only_through_the_gog_catalog()
    {
        var antiCheat = new FakeAntiCheat(BlockedShooter());
        var gog = GogCatalog();
        var orchestrator = new ScanOrchestrator([Gog()], Database, null, antiCheat, gogCatalog: gog);

        var results = (await orchestrator.RunAsync()).ToDictionary(r => r.App.DisplayName);

        var native = results["Native Linux Game"];
        Assert.Equal(CompatibilityStatus.Full, native.Status);
        Assert.Equal(CompatibilitySources.GogCatalog, native.SourceName);
        Assert.Equal(CompatibilitySources.GogNativeLinuxNote, native.Notes);
        Assert.Equal("https://www.gog.com/en/game/native_linux_game", native.SourceUrl);

        var windowsOnly = results["Windows Only Game"];
        Assert.Equal(CompatibilityStatus.Unknown, windowsOnly.Status);
        Assert.Equal(CompatibilitySources.GogWindowsOnlyNote, windowsOnly.Notes);

        // A GOG game never falls back to the community database, even when a desktop entry shares its name.
        Assert.Equal(CompatibilityStatus.Unknown, results["Steam"].Status);
        Assert.Equal(CompatibilitySources.GogWindowsOnlyNote, results["Steam"].Notes);
        Assert.Null(results["Steam"].MatchedEntryId);
        Assert.Equal("Not listed in the GOG catalog", results["Unlisted Game"].Notes);

        var blocked = results["Blocked Shooter"];
        Assert.Equal(CompatibilityStatus.None, blocked.Status); // Denied overrides a native GOG build
        Assert.StartsWith("Anti-Cheat Blocked (BattlEye)", blocked.Notes, StringComparison.Ordinal);

        Assert.Equal(1, antiCheat.Calls);
        Assert.Equal(["1", "2", "3", "4", "5"], gog.Requested.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Offline_mode_makes_zero_network_calls_for_any_source()
    {
        var gog = GogCatalog();
        var antiCheat = new FakeAntiCheat(BlockedShooter());
        var source = new FakeSource(FlathubFixture());
        var protonDb = new CountingProtonDb();
        var orchestrator = new ScanOrchestrator(
            [Desktop(), Gog(), StubScanner.Returning("Steam", Apps.Steam(570, "Dota 2"))],
            Database, protonDb, antiCheat, gogCatalog: gog, appSources: [source]);

        var results = await orchestrator.RunAsync(new ScanOptions { OfflineMode = true }, null, CancellationToken.None);

        Assert.Empty(gog.Requested);
        Assert.Equal(0, antiCheat.Calls);
        Assert.Equal(0, source.Loads);
        Assert.Equal(0, protonDb.Calls);
        Assert.All(results.Where(r => r.App.HasStoreId && r.SourceName != CompatibilitySources.CommunityDatabase),
            r => Assert.Equal(CompatibilitySources.LookupUnavailableNote, r.Notes));
    }

    [Fact]
    public async Task Gog_failures_trip_their_own_circuit_breaker()
    {
        var (log, events) = NewLog();
        var gog = new FakeGog(id => new GogProductLookup(id, LookupOutcome.Unavailable, false, null, "network error"));
        var games = Enumerable.Range(1, 40).Select(i => Apps.Gog(i.ToString(System.Globalization.CultureInfo.InvariantCulture), $"Game {i:000}")).ToArray();
        var orchestrator = new ScanOrchestrator([StubScanner.Returning("GOG", games)], Database, null, null, log, gogCatalog: gog);

        var results = await orchestrator.RunAsync();

        Assert.Equal(40, results.Count);
        Assert.All(results, r => Assert.Equal(CompatibilitySources.LookupUnavailableNote, r.Notes));
        Assert.InRange(gog.Requested.Count, ScanOrchestrator.OfflineFailureThreshold, ScanOrchestrator.OfflineFailureThreshold + ScanOrchestrator.MaxConcurrentGameLookups);
        Assert.Single(events, e => e.Message.StartsWith("GOG Catalog: unreachable", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Gog_entry_wins_over_its_registry_duplicate()
    {
        var registry = StubScanner.Returning("Windows Registry", Apps.Registry("Native Linux Game", "GOG.com", "1.0"));
        var orchestrator = new ScanOrchestrator([registry, Gog()], Database, null, null, gogCatalog: GogCatalog());

        var results = await orchestrator.RunAsync();

        var game = Assert.Single(results, r => r.App.DisplayName == "Native Linux Game");
        Assert.Equal(ScanSource.Gog, game.App.Source);
        Assert.Equal(CompatibilitySources.GogCatalog, game.SourceName);
    }

    private sealed class CountingProtonDb : IProtonDbClient
    {
        private int _calls;

        public int Calls => _calls;

        public Task<ProtonDbSummary> GetSummaryAsync(int appId, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return Task.FromResult(new ProtonDbSummary(appId, LookupOutcome.Found, "gold", CompatibilityStatus.Full));
        }
    }
}
