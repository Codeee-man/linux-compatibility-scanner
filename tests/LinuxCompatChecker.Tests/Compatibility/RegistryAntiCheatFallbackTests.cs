using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Compatibility.External;
using LinuxCompatChecker.Core.Data;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Scanning;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Compatibility;

/// <summary>
/// Standalone launcher games (Riot Client, Battle.net, EA app, Ubisoft Connect) are found only in the Windows registry;
/// after Flathub and the community database, the already-loaded AreWeAntiCheatYet dataset is checked by guarded title.
/// </summary>
public sealed class RegistryAntiCheatFallbackTests
{
    private static readonly LocalAppDatabaseResolver Database = new(AppDatabase.LoadEmbedded());

    // Trap entries named like desktop apps prove that Flathub / apps-db.json results are never overridden.
    private const string AntiCheatJson = """
        [
          { "name": "Valorant", "status": "Denied", "anticheats": ["Vanguard"],
            "storeIds": { "epic": { "namespace": "cbd5b3d310a54b12bf3fe8c41994174f", "slug": "valorant" } } },
          { "name": "League of Legends", "status": "Denied", "anticheats": ["Vanguard"], "storeIds": {} },
          { "name": "Overwatch 2", "status": "Supported", "anticheats": ["Warden"], "storeIds": { "steam": "2357570" } },
          { "name": "Battlefield Hardline", "status": "Broken", "anticheats": ["PunkBuster"], "storeIds": {} },
          { "name": "Long Running Title", "status": "Running", "anticheats": [], "storeIds": {} },
          { "name": "Planned Adventure", "status": "Planned", "anticheats": ["Easy Anti-Cheat"], "storeIds": {} },
          { "name": "Rust", "status": "Denied", "anticheats": ["Easy Anti-Cheat"], "storeIds": { "steam": "252490" } },
          { "name": "Twin Title", "status": "Denied", "anticheats": ["BattlEye"], "storeIds": {} },
          { "name": "Twin Title", "status": "Supported", "anticheats": ["BattlEye"], "storeIds": {} },
          { "name": "Discord", "status": "Denied", "anticheats": ["Trap"], "storeIds": {} },
          { "name": "OBS Studio", "status": "Denied", "anticheats": ["Trap"], "storeIds": {} }
        ]
        """;

    private sealed class FakeAntiCheat(AntiCheatDataset dataset) : IAntiCheatClient
    {
        public int Calls { get; private set; }

        public Task<AntiCheatDataset> LoadDatasetAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(dataset);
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

    private static IAppScanner Registry(params ScannedApp[] apps) => StubScanner.Returning("Windows Registry", apps);

    private static IAppScanner RiotAndBattleNet() => Registry(
        Apps.Registry("VALORANT", "Riot Games, Inc"),
        Apps.Registry("League of Legends", "Riot Games, Inc"),
        Apps.Registry("Overwatch 2", "Blizzard Entertainment"),
        Apps.Registry("Battlefield Hardline", "Electronic Arts"),
        Apps.Registry("Long Running Title", "Some Studio"),
        Apps.Registry("Planned Adventure", "Some Studio"),
        Apps.Registry("Rust", "The Rust Project Developers"),
        Apps.Registry("Twin Title", "Some Studio"),
        Apps.Registry("Discord", "Discord Inc."),
        Apps.Registry("OBS Studio", "OBS Project"),
        Apps.Registry("Unrelated Utility", "Acme"));

    private static ScanOrchestrator Orchestrator(IAppScanner scanner, FakeAntiCheat antiCheat, FakeSource? flathub = null) =>
        new([scanner], Database, null, antiCheat, appSources: flathub is null ? null : [flathub]);

    private static async Task<Dictionary<string, CompatibilityResult>> RunAsync(ScanOrchestrator orchestrator, bool offline = false) =>
        (await orchestrator.RunAsync(new ScanOptions { OfflineMode = offline }, null, CancellationToken.None)).ToDictionary(r => r.App.DisplayName);

    [Theory]
    [InlineData("VALORANT")]
    [InlineData("League of Legends")]
    [InlineData("Battlefield Hardline")]
    public async Task Registry_games_with_blocking_anti_cheat_resolve_to_none(string name)
    {
        var results = await RunAsync(Orchestrator(RiotAndBattleNet(), new FakeAntiCheat(AntiCheatDataset.Parse(AntiCheatJson))));

        var result = results[name];
        Assert.Equal(CompatibilityStatus.None, result.Status);
        Assert.StartsWith("Anti-Cheat Blocked (", result.Notes, StringComparison.Ordinal);
        Assert.Equal(CompatibilitySources.AreWeAntiCheatYet, result.SourceName);
        Assert.Equal("https://areweanticheatyet.com/", result.SourceUrl);
        Assert.True(result.AntiCheat?.IsBlocking);
        Assert.Equal(ScanSource.WindowsRegistry, result.App.Source);
        Assert.Equal(AppItemType.Game, result.App.Type);
        Assert.Null(result.MatchedEntryId);
    }

    [Fact]
    public async Task Riot_titles_show_the_vanguard_block()
    {
        var results = await RunAsync(Orchestrator(RiotAndBattleNet(), new FakeAntiCheat(AntiCheatDataset.Parse(AntiCheatJson))));

        Assert.Equal("Anti-Cheat Blocked (Vanguard)", results["VALORANT"].Notes);
        Assert.Equal("Anti-Cheat Blocked (Vanguard)", results["League of Legends"].Notes);
    }

    [Theory]
    [InlineData("Overwatch 2", "Anti-cheat supported on Linux (verify Wine/Proton compatibility); Anti-Cheat: Supported (Warden)")]
    [InlineData("Long Running Title", "Anti-cheat supported on Linux (verify Wine/Proton compatibility)")]
    public async Task Registry_games_with_supported_anti_cheat_stay_unknown_with_a_note(string name, string notes)
    {
        var results = await RunAsync(Orchestrator(RiotAndBattleNet(), new FakeAntiCheat(AntiCheatDataset.Parse(AntiCheatJson))));

        var result = results[name];
        Assert.Equal(CompatibilityStatus.Unknown, result.Status);
        Assert.Equal(notes, result.Notes);
        Assert.Equal(CompatibilitySources.AreWeAntiCheatYet, result.SourceName);
        Assert.Equal("https://areweanticheatyet.com/", result.SourceUrl);
        Assert.Equal(AppItemType.Game, result.App.Type);
    }

    [Theory]
    [InlineData("Planned Adventure")] // neither blocking nor supported
    [InlineData("Rust")]              // short single-word title: collision guard
    [InlineData("Twin Title")]        // ambiguous title in the dataset
    [InlineData("Unrelated Utility")] // not listed
    public async Task Guarded_or_unlisted_titles_keep_the_plain_unknown_result(string name)
    {
        var results = await RunAsync(Orchestrator(RiotAndBattleNet(), new FakeAntiCheat(AntiCheatDataset.Parse(AntiCheatJson))));

        var result = results[name];
        Assert.Equal(CompatibilityStatus.Unknown, result.Status);
        Assert.Equal("Not in the community database yet", result.Notes);
        Assert.Equal(CompatibilitySources.CommunityDatabase, result.SourceName);
        Assert.Null(result.AntiCheat);
        Assert.Equal(AppItemType.Application, result.App.Type);
    }

    [Fact]
    public async Task Flathub_and_community_database_results_are_never_overridden()
    {
        var flathub = new FakeSource(FlathubCatalog.FromComponents(
            [new FlathubComponent("com.obsproject.Studio", "OBS Studio", "OBS Project", null)]));
        var results = await RunAsync(Orchestrator(RiotAndBattleNet(), new FakeAntiCheat(AntiCheatDataset.Parse(AntiCheatJson)), flathub));

        var obs = results["OBS Studio"];
        Assert.Equal(CompatibilityStatus.Full, obs.Status);
        Assert.Equal(CompatibilitySources.FlathubVerified, obs.SourceName);
        Assert.Null(obs.AntiCheat);

        var discord = results["Discord"];
        Assert.Equal(CompatibilityStatus.Full, discord.Status);
        Assert.Equal("discord", discord.MatchedEntryId);
        Assert.Null(discord.AntiCheat);
        Assert.Equal(AppItemType.Application, discord.App.Type);
    }

    [Fact]
    public async Task Desktop_only_scans_load_the_dataset_once_and_make_no_other_requests()
    {
        var antiCheat = new FakeAntiCheat(AntiCheatDataset.Parse(AntiCheatJson));

        await RunAsync(Orchestrator(RiotAndBattleNet(), antiCheat));

        Assert.Equal(1, antiCheat.Calls);
    }

    [Fact]
    public async Task Offline_mode_makes_zero_network_calls_and_skips_the_fallback()
    {
        var antiCheat = new FakeAntiCheat(AntiCheatDataset.Parse(AntiCheatJson));
        var flathub = new FakeSource(FlathubCatalog.FromComponents([]));

        var results = await RunAsync(Orchestrator(RiotAndBattleNet(), antiCheat, flathub), offline: true);

        Assert.Equal(0, antiCheat.Calls);
        Assert.Equal(0, flathub.Loads);
        Assert.Equal(CompatibilityStatus.Unknown, results["VALORANT"].Status);
        Assert.Null(results["VALORANT"].AntiCheat);
        Assert.Equal(CompatibilityStatus.Full, results["Discord"].Status); // community database still works offline
    }

    [Fact]
    public async Task Unavailable_dataset_leaves_registry_games_unknown()
    {
        var results = await RunAsync(Orchestrator(RiotAndBattleNet(), new FakeAntiCheat(AntiCheatDataset.Unavailable("network error"))));

        Assert.Equal(CompatibilityStatus.Unknown, results["VALORANT"].Status);
        Assert.Equal("Not in the community database yet", results["VALORANT"].Notes);
    }

    [Theory]
    [InlineData("valorant", true)]
    [InlineData("league of legends", true)]
    [InlineData("overwatch 2", true)]
    [InlineData("crysis", true)]
    [InlineData("rust", false)]
    [InlineData("squad", false)]
    [InlineData("dayz", false)]
    [InlineData("2xko", false)]
    [InlineData("123456", false)]
    [InlineData("a 1", false)]
    [InlineData("", false)]
    public void Collision_guard_requires_distinctive_titles(string key, bool expected)
    {
        Assert.Equal(expected, AntiCheatDataset.IsDistinctiveTitleKey(key));
    }

    [Fact]
    public void Title_lookup_skips_ambiguous_and_short_titles_but_store_id_lookup_is_unchanged()
    {
        var dataset = AntiCheatDataset.Parse(AntiCheatJson);

        Assert.Equal("Valorant", dataset.FindByDistinctiveTitle("VALORANT")?.Name);
        Assert.Null(dataset.FindByDistinctiveTitle("Rust"));
        Assert.Null(dataset.FindByDistinctiveTitle("Twin Title"));
        Assert.Equal("Rust", dataset.Find(252490, "Rust")?.Name); // Steam AppID matching still works
    }
}
