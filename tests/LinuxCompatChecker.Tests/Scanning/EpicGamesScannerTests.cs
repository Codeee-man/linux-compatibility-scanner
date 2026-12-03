using System.Reflection;
using System.Text.Json;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.IO;
using LinuxCompatChecker.Core.Scanning;
using LinuxCompatChecker.Core.Scanning.Epic;
using LinuxCompatChecker.Core.Scanning.Registry;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Scanning;

public sealed class EpicGamesScannerTests
{
    private const string ProgramData = @"C:\ProgramData";
    private const string Manifests = @"C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests";

    // Realistic Epic Games Launcher manifest (trimmed). Values that must never be extracted carry identities.
    private static string Manifest(
        string displayName,
        string appName,
        string catalogNamespace,
        bool incomplete = false,
        string? mainGameAppName = null,
        string categories = "\"public\", \"games\", \"applications\"") => $$"""
        {
            "FormatVersion": 0,
            "bIsIncompleteInstall": {{(incomplete ? "true" : "false")}},
            "LaunchCommand": "-epicuserid=0123456789abcdef0123456789abcdef",
            "LaunchExecutable": "Binaries/Win64/Game.exe",
            "ManifestLocation": "C:\\ProgramData/Epic/EpicGamesLauncher/Data/Manifests",
            "bIsApplication": true,
            "bIsExecutable": true,
            "AppCategories": [ {{categories}} ],
            "DisplayName": "{{displayName}}",
            "InstallationGuid": "3F2504E04F8911D39A0C0305E82C3301",
            "InstallLocation": "D:\\Users\\jdoe\\Epic Games\\{{appName}}",
            "InstallSize": 32212254720,
            "StagingLocation": "D:\\Users\\jdoe\\Epic Games\\{{appName}}/.egstore/bps",
            "CatalogNamespace": "{{catalogNamespace}}",
            "CatalogItemId": "4fe75bbc5a674f4f9b356b5c90567da5",
            "AppName": "{{appName}}",
            "AppVersionString": "++Fortnite+Release-33.00-CL-12345678-Windows",
            "MainGameCatalogNamespace": "{{catalogNamespace}}",
            "MainGameAppName": "{{mainGameAppName ?? appName}}",
            "OwnershipToken": "false",
            "AccountId": "0123456789abcdef0123456789abcdef",
            "Nested": { "InstallLocation": "C:\\Users\\jdoe" }
        }
        """;

    private static InMemoryFileSystem Fixture() => new InMemoryFileSystem()
        .AddFile(Manifests + @"\A1.item", Manifest("Fortnite", "Fortnite", "fn"))
        .AddFile(Manifests + @"\A2.item", Manifest("Rocket League®", "Sugar", "9773aa1aa54f4f7b80e44bef04986cea"))
        .AddFile(Manifests + @"\B1.item", Manifest("Half Installed Game", "HalfGame", "ns-half", incomplete: true))
        .AddFile(Manifests + @"\B2.item", Manifest("Unreal Engine", "UE_5.4", "ue", categories: "\"engines\""))
        .AddFile(Manifests + @"\B3.item", Manifest("Some Plugin", "SomePlugin", "ns-plugin", categories: "\"plugins\""))
        .AddFile(Manifests + @"\B4.item", Manifest("Fortnite Expansion Pack", "FortniteDlc", "fn", mainGameAppName: "Fortnite"))
        .AddFile(Manifests + @"\B5.item", Manifest("Creator Tool", "CreatorTool", "ns-tool", categories: "\"applications\""))
        .AddFile(Manifests + @"\C1.item", "{ this is not json")
        .AddFile(Manifests + @"\notes.txt", "ignored");

    [Fact]
    public async Task Lists_complete_base_games_with_public_identifiers_only()
    {
        var games = await new EpicGamesScanner(new FakeRegistryReader(), Fixture(), programDataPath: ProgramData).ScanAsync(CancellationToken.None);

        Assert.Equal(["Fortnite", "Rocket League®"], games.Select(g => g.DisplayName).Order(StringComparer.Ordinal));
        Assert.All(games, g =>
        {
            Assert.Equal(AppItemType.Game, g.Type);
            Assert.Equal(ScanSource.Epic, g.Source);
            Assert.Equal(EpicGamesScanner.EpicPublisher, g.Publisher);
            Assert.Null(g.SteamAppId);
            Assert.Null(g.GogGameId);
            Assert.True(g.HasStoreId);
        });

        var fortnite = games.Single(g => g.DisplayName == "Fortnite");
        Assert.Equal("Fortnite", fortnite.EpicAppName);
        Assert.Equal("fn", fortnite.EpicCatalogNamespace);
        Assert.Equal("Sugar", games.Single(g => g.DisplayName == "Rocket League®").EpicAppName);
    }

    [Fact]
    public async Task Never_extracts_install_locations_or_account_ids()
    {
        var fileSystem = new RecordingFileSystem(Fixture());
        var games = await new EpicGamesScanner(new FakeRegistryReader(), fileSystem, programDataPath: ProgramData).ScanAsync(CancellationToken.None);

        // Results carry no paths, GUIDs or account IDs.
        var serialized = JsonSerializer.Serialize(games);
        foreach (var forbidden in new[] { "jdoe", "Users", "Epic Games\\\\", ".egstore", "Win64", "0123456789abcdef", "3F2504E0", "4fe75bbc" })
        {
            Assert.DoesNotContain(forbidden, serialized, StringComparison.OrdinalIgnoreCase);
        }

        // The install location is never touched on disk: only the manifest folder and its files are accessed.
        Assert.NotEmpty(fileSystem.Paths);
        Assert.All(fileSystem.Paths, p => Assert.StartsWith(Manifests, p.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase));

        // Only the public fields are extracted from the manifest.
        Assert.Equal(
            ["AppCategories", "AppName", "CatalogItemId", "CatalogNamespace", "DisplayName", "MainGameAppName", "bIsIncompleteInstall"],
            EpicGamesScanner.ManifestFields.Order(StringComparer.Ordinal));
        var parsed = EpicGamesScanner.ParseManifest(Manifest("Fortnite", "Fortnite", "fn"))!;
        Assert.DoesNotContain(
            typeof(EpicManifest).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.GetValue(parsed)?.ToString() ?? string.Empty),
            v => v.Contains("jdoe", StringComparison.OrdinalIgnoreCase) || v.Contains(@":\", StringComparison.Ordinal));
    }

    [Fact]
    public void Scanned_app_has_no_path_or_account_properties()
    {
        var names = typeof(ScannedApp).GetProperties().Select(p => p.Name).ToList();

        foreach (var forbidden in new[] { "Install", "Location", "Path", "Executable", "Account", "User", "Uninstall" })
        {
            Assert.DoesNotContain(names, n => n.Contains(forbidden, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Theory]
    [InlineData(false, null, "\"games\"", true)]
    [InlineData(true, null, "\"games\"", false)]          // incomplete install
    [InlineData(false, "BaseGame", "\"games\"", false)]   // DLC / add-on of another app
    [InlineData(false, null, "\"engines\"", false)]       // Unreal Engine
    [InlineData(false, null, "\"plugins\"", false)]       // engine plugin
    [InlineData(false, null, "\"games\", \"addons\"", false)]
    [InlineData(false, null, "\"applications\"", false)]  // non-game launcher app
    [InlineData(false, null, "", true)]                   // no categories listed
    public void Classifies_base_games(bool incomplete, string? mainGame, string categories, bool expected)
    {
        var manifest = EpicGamesScanner.ParseManifest(Manifest("Title", "TitleApp", "ns", incomplete, mainGame, categories))!;

        Assert.Equal(expected, EpicGamesScanner.IsInstalledGame(manifest));
    }

    [Fact]
    public void Engine_builds_are_skipped_by_app_name()
    {
        var manifest = EpicGamesScanner.ParseManifest(Manifest("Unreal Engine 5.4", "UE_5.4", "ue", categories: ""))!;

        Assert.False(EpicGamesScanner.IsInstalledGame(manifest));
    }

    [Fact]
    public async Task Logs_counts_only_and_skips_unreadable_manifests()
    {
        var log = new ScanLog();
        var events = new List<ScanLogEvent>();
        log.EventLogged += (_, e) => events.Add(e);

        await new EpicGamesScanner(new FakeRegistryReader(), Fixture(), log, ProgramData).ScanAsync(CancellationToken.None);

        Assert.Contains(events, e => e.Message == "Epic Games: 2 game(s) found, 5 incomplete/engine/DLC item(s) skipped");
        var warning = Assert.Single(events, e => e.Category == ScanLogCategory.Warning);
        Assert.Equal("Epic Games: 1 unreadable manifest(s) skipped", warning.Message);
        Assert.All(events, e => Assert.DoesNotContain("ProgramData", e.Message, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Falls_back_to_the_launcher_app_data_path_from_the_registry()
    {
        var registry = new FakeRegistryReader()
            .AddKey(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Epic Games\EpicGamesLauncher", new() { ["AppDataPath"] = @"E:\EpicData\" });
        var fileSystem = new InMemoryFileSystem().AddFile(@"E:\EpicData\Manifests\X.item", Manifest("Fortnite", "Fortnite", "fn"));

        var games = await new EpicGamesScanner(registry, fileSystem, programDataPath: ProgramData).ScanAsync(CancellationToken.None);

        Assert.Equal(["Fortnite"], games.Select(g => g.DisplayName));
        Assert.Equal(["AppDataPath"], registry.ReadValueNames.Distinct());
    }

    [Fact]
    public async Task Missing_launcher_returns_nothing()
    {
        var log = new ScanLog();
        var events = new List<ScanLogEvent>();
        log.EventLogged += (_, e) => events.Add(e);

        var games = await new EpicGamesScanner(new FakeRegistryReader(), new InMemoryFileSystem(), log, ProgramData).ScanAsync(CancellationToken.None);

        Assert.Empty(games);
        Assert.Contains(events, e => e.Message == "Epic Games: launcher manifests not found");
    }

    [Fact]
    public async Task Denied_launcher_registry_key_is_skipped()
    {
        var registry = new FakeRegistryReader()
            .FailOn(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Epic Games\EpicGamesLauncher", () => new UnauthorizedAccessException("denied"))
            .AddKey(RegistryRoot.LocalMachine, @"SOFTWARE\Epic Games\EpicGamesLauncher", new() { ["AppDataPath"] = @"E:\EpicData" });
        var fileSystem = new InMemoryFileSystem().AddFile(@"E:\EpicData\Manifests\X.item", Manifest("Fortnite", "Fortnite", "fn"));

        var games = await new EpicGamesScanner(registry, fileSystem, programDataPath: ProgramData).ScanAsync(CancellationToken.None);

        Assert.Single(games);
    }

    [Fact]
    public async Task Duplicate_manifests_of_one_app_are_listed_once()
    {
        var fileSystem = Fixture().AddFile(Manifests + @"\D1.item", Manifest("Fortnite", "Fortnite", "fn"));

        var games = await new EpicGamesScanner(new FakeRegistryReader(), fileSystem, programDataPath: ProgramData).ScanAsync(CancellationToken.None);

        Assert.Single(games, g => g.EpicAppName == "Fortnite");
    }

    [Fact]
    public void Non_object_manifest_is_rejected_and_invalid_json_throws()
    {
        Assert.Null(EpicGamesScanner.ParseManifest("[1, 2]"));
        Assert.ThrowsAny<JsonException>(() => EpicGamesScanner.ParseManifest("{ \"DisplayName\": "));
    }

    /// <summary>Records every path the scanner touches.</summary>
    private sealed class RecordingFileSystem(IFileSystem inner) : IFileSystem
    {
        public List<string> Paths { get; } = [];

        public bool DirectoryExists(string path)
        {
            Paths.Add(path);
            return inner.DirectoryExists(path);
        }

        public bool FileExists(string path)
        {
            Paths.Add(path);
            return inner.FileExists(path);
        }

        public IEnumerable<string> EnumerateFiles(string directory, string searchPattern)
        {
            Paths.Add(directory);
            return inner.EnumerateFiles(directory, searchPattern);
        }

        public Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken)
        {
            Paths.Add(path);
            return inner.ReadAllTextAsync(path, cancellationToken);
        }
    }
}
