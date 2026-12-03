using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.Scanning;
using LinuxCompatChecker.Core.Scanning.Registry;
using LinuxCompatChecker.Core.Scanning.Steam;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Scanning;

public sealed class SteamLibraryScannerTests
{
    private const string SteamRoot = @"C:\Program Files (x86)\Steam";

    private static InMemoryFileSystem StandardInstall() => new InMemoryFileSystem()
        .AddFile(SteamRoot + @"\steamapps\libraryfolders.vdf", SteamParsingTests.ModernLibraryFolders)
        .AddFile(SteamRoot + @"\steamapps\appmanifest_570.acf", SteamParsingTests.Manifest(570, "Dota 2"))
        .AddFile(SteamRoot + @"\steamapps\appmanifest_228980.acf", SteamParsingTests.Manifest(228980, "Steamworks Common Redistributables"))
        .AddFile(SteamRoot + @"\steamapps\appmanifest_2805730.acf", SteamParsingTests.Manifest(2805730, "Proton 9.0"))
        .AddFile(SteamRoot + @"\steamapps\appmanifest_1628350.acf", SteamParsingTests.Manifest(1628350, "Steam Linux Runtime 3.0 (sniper)"))
        .AddFile(SteamRoot + @"\steamapps\appmanifest_999.acf", "\"AppState\" { \"appid\" ")
        .AddFile(SteamRoot + @"\steamapps\notamanifest.txt", "ignored")
        .AddFile(@"D:\SteamLibrary\steamapps\appmanifest_1172470.acf", SteamParsingTests.Manifest(1172470, "Apex Legends"))
        .AddFile(@"D:\SteamLibrary\steamapps\appmanifest_1245620.acf", SteamParsingTests.Manifest(1245620, "ELDEN RING"));

    private static FakeRegistryReader SteamRegistry(string root = "c:/program files (x86)/steam") =>
        new FakeRegistryReader().AddKey(RegistryRoot.CurrentUser, @"Software\Valve\Steam", new() { ["SteamPath"] = root });

    [Fact]
    public async Task Finds_games_across_all_libraries_and_filters_runtimes()
    {
        var games = await new SteamLibraryScanner(SteamRegistry(), StandardInstall()).ScanAsync(CancellationToken.None);

        Assert.Equal([570, 1172470, 1245620], games.Select(g => g.SteamAppId!.Value).Order());
        Assert.All(games, g =>
        {
            Assert.Equal(ScanSource.Steam, g.Source);
            Assert.Equal(AppItemType.Game, g.Type);
        });
        Assert.Contains(games, g => g is { SteamAppId: 1245620, DisplayName: "ELDEN RING" });
    }

    [Fact]
    public async Task Legacy_libraryfolders_format_is_supported()
    {
        var fs = new InMemoryFileSystem()
            .AddFile(SteamRoot + @"\steamapps\libraryfolders.vdf", SteamParsingTests.LegacyLibraryFolders)
            .AddFile(SteamRoot + @"\steamapps\appmanifest_570.acf", SteamParsingTests.Manifest(570, "Dota 2"))
            .AddFile(@"E:\Games\Steam\steamapps\appmanifest_413150.acf", SteamParsingTests.Manifest(413150, "Stardew Valley"));

        var games = await new SteamLibraryScanner(SteamRegistry(), fs).ScanAsync(CancellationToken.None);

        Assert.Equal([570, 413150], games.Select(g => g.SteamAppId!.Value).Order());
    }

    [Fact]
    public async Task Duplicate_library_entries_and_manifests_are_counted_once()
    {
        var fs = new InMemoryFileSystem()
            .AddFile(SteamRoot + @"\steamapps\libraryfolders.vdf", """
                "libraryfolders" { "0" { "path" "C:\\Program Files (x86)\\Steam" } "1" { "path" "c:/program files (x86)/steam/" } "2" { "path" "D:\\Lib" } }
                """)
            .AddFile(SteamRoot + @"\steamapps\appmanifest_570.acf", SteamParsingTests.Manifest(570, "Dota 2"))
            .AddFile(@"D:\Lib\steamapps\appmanifest_570.acf", SteamParsingTests.Manifest(570, "Dota 2"));

        var games = await new SteamLibraryScanner(SteamRegistry(), fs).ScanAsync(CancellationToken.None);

        Assert.Single(games);
    }

    [Fact]
    public async Task Falls_back_to_hklm_install_path_then_default_location()
    {
        var hklm = new FakeRegistryReader().AddKey(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", new() { ["InstallPath"] = @"E:\Steam" });
        var fsE = new InMemoryFileSystem().AddFile(@"E:\Steam\steamapps\appmanifest_10.acf", SteamParsingTests.Manifest(10, "Counter-Strike"));
        Assert.Single(await new SteamLibraryScanner(hklm, fsE).ScanAsync(CancellationToken.None));

        var noRegistry = new FakeRegistryReader();
        Assert.Equal(SteamRoot, SteamLocator.FindSteamRoot(noRegistry, StandardInstall()));
        Assert.Equal(3, (await new SteamLibraryScanner(noRegistry, StandardInstall()).ScanAsync(CancellationToken.None)).Count);
    }

    [Fact]
    public async Task Missing_steam_returns_empty_and_logs_info()
    {
        var log = new ScanLog();
        var events = new List<ScanLogEvent>();
        log.EventLogged += (_, e) => events.Add(e);

        var games = await new SteamLibraryScanner(new FakeRegistryReader(), new InMemoryFileSystem(), log).ScanAsync(CancellationToken.None);

        Assert.Empty(games);
        Assert.Contains(events, e => e.Category == ScanLogCategory.Info && e.Message.Contains("not found", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Corrupt_libraryfolders_still_scans_main_library_and_warns()
    {
        var log = new ScanLog();
        var events = new List<ScanLogEvent>();
        log.EventLogged += (_, e) => events.Add(e);
        var fs = new InMemoryFileSystem()
            .AddFile(SteamRoot + @"\steamapps\libraryfolders.vdf", "\"libraryfolders\" { \"0\" { ")
            .AddFile(SteamRoot + @"\steamapps\appmanifest_570.acf", SteamParsingTests.Manifest(570, "Dota 2"));

        var games = await new SteamLibraryScanner(SteamRegistry(), fs, log).ScanAsync(CancellationToken.None);

        Assert.Single(games);
        Assert.Contains(events, e => e.Category == ScanLogCategory.Warning);
    }

    [Fact]
    public async Task Unreadable_manifests_are_skipped_with_warning_and_no_paths_logged()
    {
        var log = new ScanLog();
        var events = new List<ScanLogEvent>();
        log.EventLogged += (_, e) => events.Add(e);

        await new SteamLibraryScanner(SteamRegistry(), StandardInstall(), log).ScanAsync(CancellationToken.None);

        Assert.Contains(events, e => e.Category == ScanLogCategory.Warning && e.Message.Contains("1 unreadable", StringComparison.Ordinal));
        Assert.All(events, e => Assert.DoesNotContain(":\\", e.Message, StringComparison.Ordinal));
    }
}
