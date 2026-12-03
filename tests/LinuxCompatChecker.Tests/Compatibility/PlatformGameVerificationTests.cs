using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Data;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Scanning;
using LinuxCompatChecker.Presentation.ViewModels;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Compatibility;

/// <summary>Store games (Steam, GOG, Epic) are verified only through their platforms, never the community database.</summary>
public sealed class PlatformGameVerificationTests
{
    // Embedded database plus trap entries named like the store games below.
    private static readonly LocalAppDatabaseResolver Database = new(AppDatabase.LoadEmbedded().Concat(
    [
        new AppDatabaseEntry { Id = "zz-trap-epic", Name = "Unlisted Epic Game", Aliases = ["Unlisted Epic Game"], Status = CompatibilityStatus.Full },
        new AppDatabaseEntry { Id = "zz-trap-steam", Name = "Unlisted Steam Game", Aliases = ["Unlisted Steam Game"], Status = CompatibilityStatus.Full },
    ]));

    private sealed class FakeAntiCheat(AntiCheatDataset dataset) : IAntiCheatClient
    {
        public int Calls { get; private set; }

        public Task<AntiCheatDataset> LoadDatasetAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(dataset);
        }
    }

    private sealed class CountingProtonDb : IProtonDbClient
    {
        public int Calls;

        public Task<ProtonDbSummary> GetSummaryAsync(int appId, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(new ProtonDbSummary(appId, LookupOutcome.NotFound, null, CompatibilityStatus.Unknown));
        }
    }

    private const string AntiCheatJson = """
        [
          { "name": "Vanguard Shooter", "status": "Denied", "anticheats": ["Vanguard"],
            "storeIds": { "epic": { "namespace": "ns-vanguard", "slug": "vanguard-shooter" } } },
          { "name": "Broken Royale", "status": "Broken", "anticheats": ["Easy Anti-Cheat"],
            "storeIds": { "steam": "123", "epic": { "namespace": "ns-broken", "slug": "broken-royale" } } },
          { "name": "Running Brawler", "status": "Running", "anticheats": ["Easy Anti-Cheat"],
            "storeIds": { "epic": { "namespace": "ns-running", "slug": "running-brawler" } } },
          { "name": "Supported By Title", "status": "Supported", "anticheats": ["BattlEye"], "storeIds": {} },
          { "name": "Planned Racer", "status": "Planned", "anticheats": ["EA Javelin"],
            "storeIds": { "epic": { "namespace": "ns-planned" } } }
        ]
        """;

    private static IAppScanner EpicScanner() => StubScanner.Returning(
        "Epic Games",
        Apps.Epic("VanguardApp", "Renamed In Launcher", "ns-vanguard"), // matched by namespace, not title
        Apps.Epic("BrokenApp", "Broken Royale", "ns-other"),             // matched by title
        Apps.Epic("RunningApp", "Running Brawler", "ns-running"),
        Apps.Epic("SupportedApp", "Supported By Title"),
        Apps.Epic("PlannedApp", "Planned Racer", "ns-planned"),
        Apps.Epic("UnlistedApp", "Unlisted Epic Game", "ns-unlisted"));

    private static async Task<Dictionary<string, CompatibilityResult>> RunAsync(ScanOrchestrator orchestrator, bool offline = false) =>
        (await orchestrator.RunAsync(new ScanOptions { OfflineMode = offline }, null, CancellationToken.None)).ToDictionary(r => r.App.DisplayName);

    [Fact]
    public void Anti_cheat_dataset_indexes_epic_namespaces()
    {
        var dataset = AntiCheatDataset.Parse(AntiCheatJson);

        Assert.Equal("ns-vanguard", dataset.Games.Single(g => g.Name == "Vanguard Shooter").EpicNamespace);
        Assert.Null(dataset.Games.Single(g => g.Name == "Supported By Title").EpicNamespace);
        Assert.Equal("Vanguard Shooter", dataset.Find(null, "NS-VANGUARD", "Whatever")?.Name);
        Assert.Equal("Broken Royale", dataset.Find(123, "ns-vanguard", null)?.Name); // Steam AppID wins
        Assert.Equal("Supported By Title", dataset.Find(null, "ns-missing", "Supported By Title")?.Name);
        Assert.Null(dataset.Find(null, "ns-missing", "Nothing Like It"));
    }

    [Fact]
    public async Task Epic_games_are_checked_against_are_we_anti_cheat_yet_only()
    {
        var antiCheat = new FakeAntiCheat(AntiCheatDataset.Parse(AntiCheatJson));
        var protonDb = new CountingProtonDb();
        var results = await RunAsync(new ScanOrchestrator([EpicScanner()], Database, protonDb, antiCheat));

        var denied = results["Renamed In Launcher"];
        Assert.Equal(CompatibilityStatus.None, denied.Status);
        Assert.StartsWith("Anti-Cheat Blocked (Vanguard)", denied.Notes, StringComparison.Ordinal);
        Assert.Equal(CompatibilitySources.AreWeAntiCheatYetUrl, denied.SourceUrl);
        Assert.Equal(AntiCheatStatus.Denied, denied.AntiCheat?.Status);

        Assert.Equal(CompatibilityStatus.None, results["Broken Royale"].Status);

        foreach (var name in new[] { "Running Brawler", "Supported By Title" })
        {
            var supported = results[name];
            Assert.Equal(CompatibilityStatus.Unknown, supported.Status);
            Assert.StartsWith(CompatibilitySources.EpicAntiCheatSupportedNote, supported.Notes, StringComparison.Ordinal);
            Assert.Equal(CompatibilitySources.AreWeAntiCheatYetUrl, supported.SourceUrl);
        }

        var planned = results["Planned Racer"];
        Assert.Equal(CompatibilityStatus.Unknown, planned.Status);
        Assert.Equal($"{CompatibilitySources.EpicWindowsReleaseNote}; Anti-Cheat: Planned (EA Javelin)", planned.Notes);

        var unlisted = results["Unlisted Epic Game"];
        Assert.Equal(CompatibilityStatus.Unknown, unlisted.Status); // never the "Full" trap entry
        Assert.Null(unlisted.MatchedEntryId);
        Assert.Equal(CompatibilitySources.EpicWindowsReleaseNote, unlisted.Notes);
        Assert.Equal(CompatibilitySources.EpicGames, unlisted.SourceName);
        Assert.Null(unlisted.SourceUrl);

        Assert.Equal(1, antiCheat.Calls);
        Assert.Equal(0, protonDb.Calls); // Epic games never trigger per-item requests
    }

    [Fact]
    public async Task Offline_mode_makes_no_requests_and_epic_games_stay_unknown()
    {
        var antiCheat = new FakeAntiCheat(AntiCheatDataset.Parse(AntiCheatJson));
        var protonDb = new CountingProtonDb();
        var orchestrator = new ScanOrchestrator(
            [EpicScanner(), StubScanner.Returning("Steam", Apps.Steam(42, "Unlisted Steam Game"))], Database, protonDb, antiCheat);

        var results = await RunAsync(orchestrator, offline: true);

        Assert.Equal(0, antiCheat.Calls);
        Assert.Equal(0, protonDb.Calls);
        Assert.All(results.Values, r =>
        {
            Assert.Equal(CompatibilityStatus.Unknown, r.Status);
            Assert.Equal(CompatibilitySources.LookupUnavailableNote, r.Notes);
            Assert.Null(r.MatchedEntryId);
            Assert.Null(r.AntiCheat);
        });
    }

    [Fact]
    public async Task Unavailable_anti_cheat_dataset_leaves_epic_games_unknown()
    {
        var antiCheat = new FakeAntiCheat(AntiCheatDataset.Unavailable("network error"));
        var results = await RunAsync(new ScanOrchestrator([EpicScanner()], Database, null, antiCheat));

        Assert.All(results.Values, r =>
        {
            Assert.Equal(CompatibilityStatus.Unknown, r.Status);
            Assert.Equal(CompatibilitySources.LookupUnavailableNote, r.Notes);
        });
    }

    [Fact]
    public async Task Store_games_never_fall_back_to_the_community_database()
    {
        var results = await RunAsync(new ScanOrchestrator(
            [
                StubScanner.Returning("Steam", Apps.Steam(42, "Unlisted Steam Game")),
                StubScanner.Returning("GOG", Apps.Gog("77", "Discord")),
                StubScanner.Returning("Epic", Apps.Epic("TrapApp", "Unlisted Epic Game")),
                StubScanner.Returning("Registry", Apps.Registry("Google Chrome", "Google LLC")),
            ],
            Database,
            new CountingProtonDb(),
            new FakeAntiCheat(AntiCheatDataset.FromGames([]))));

        foreach (var game in new[] { "Unlisted Steam Game", "Discord", "Unlisted Epic Game" })
        {
            Assert.Equal(CompatibilityStatus.Unknown, results[game].Status);
            Assert.Null(results[game].MatchedEntryId);
            Assert.NotEqual(CompatibilitySources.CommunityDatabase, results[game].SourceName);
        }

        Assert.Equal("google-chrome", results["Google Chrome"].MatchedEntryId); // desktop apps still use it
    }

    [Fact]
    public void Deduplication_prefers_steam_then_gog_then_epic_then_registry()
    {
        var registry = Apps.Registry("Shared Title", "Some Publisher", "1.0");
        var epic = Apps.Epic("SharedApp", "Shared Title", "ns-shared");
        var gog = Apps.Gog("5", "Shared Title");
        var steam = Apps.Steam(9, "Shared Title");

        Assert.Equal(ScanSource.Epic, Single(registry, epic).Source);
        Assert.Equal(ScanSource.Epic, Single(epic, registry).Source); // order-independent
        Assert.Equal(ScanSource.Gog, Single(epic, gog, registry).Source);
        Assert.Equal(ScanSource.Steam, Single(registry, epic, gog, steam).Source);

        static ScannedApp Single(params ScannedApp[] apps) => Assert.Single(ScanResultDeduplicator.Deduplicate(apps));
    }

    [Fact]
    public void Deduplication_keeps_the_registry_version_for_epic_games()
    {
        var merged = Assert.Single(ScanResultDeduplicator.Deduplicate(
            [Apps.Registry("Shared Title", null, "2.5"), Apps.Epic("SharedApp", "Shared Title")]));

        Assert.Equal(ScanSource.Epic, merged.Source);
        Assert.Equal("SharedApp", merged.EpicAppName);
        Assert.Equal("2.5", merged.Version);
    }

    [Fact]
    public void Distinct_epic_app_names_are_never_merged()
    {
        var apps = ScanResultDeduplicator.Deduplicate([Apps.Epic("A", "Same Name"), Apps.Epic("B", "Same Name")]);

        Assert.Equal(2, apps.Count);
    }

    [Fact]
    public void Epic_rows_show_an_epic_games_subline()
    {
        var row = new ScanResultRowViewModel(
            new CompatibilityResult
            {
                App = Apps.Epic("RunningApp", "Running Brawler", "ns-running"),
                Status = CompatibilityStatus.Unknown,
                Notes = CompatibilitySources.EpicAntiCheatSupportedNote,
                SourceName = CompatibilitySources.AreWeAntiCheatYet,
                SourceUrl = CompatibilitySources.AreWeAntiCheatYetUrl,
            },
            new RecordingUrlLauncher());

        Assert.True(row.IsGame);
        Assert.Equal($"GAME · Epic Games · {CompatibilitySources.EpicAntiCheatSupportedNote}", row.Metadata);
        Assert.Equal(CompatibilitySources.AreWeAntiCheatYetUrl, row.SourceUrl);
    }
}
