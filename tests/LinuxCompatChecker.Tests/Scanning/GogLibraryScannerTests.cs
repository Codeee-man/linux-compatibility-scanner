using LinuxCompatChecker.Core.Scanning;
using LinuxCompatChecker.Core.Scanning.Gog;
using LinuxCompatChecker.Core.Scanning.Registry;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Scanning;

public sealed class GogLibraryScannerTests
{
    private const string Wow = @"SOFTWARE\WOW6432Node\GOG.com\Games";
    private const string Native = @"SOFTWARE\GOG.com\Games";

    private static FakeRegistryReader Registry() => new FakeRegistryReader()
        .AddKey(RegistryRoot.LocalMachine, Wow + @"\1207658924", new()
        {
            ["gameID"] = "1207658924",
            ["gameName"] = "Unreal Tournament 2004",
            ["path"] = @"C:\GOG Games\Unreal Tournament 2004",
            ["exe"] = @"C:\GOG Games\Unreal Tournament 2004\System\UT2004.exe",
            ["workingDir"] = @"C:\Users\jdoe\Documents",
        })
        .AddKey(RegistryRoot.LocalMachine, Wow + @"\1423049311", new() { ["gameName"] = "Cyberpunk 2077" })
        .AddKey(RegistryRoot.LocalMachine, Native + @"\1207658924", new() { ["gameID"] = "1207658924", ["gameName"] = "Unreal Tournament 2004" })
        .AddKey(RegistryRoot.LocalMachine, Wow + @"\not-a-number", new() { ["gameName"] = "Bogus" })
        .AddKey(RegistryRoot.LocalMachine, Wow + @"\1111", new() { ["gameID"] = "1111" });

    [Fact]
    public async Task Lists_gog_games_with_public_ids_only()
    {
        var games = await new GogLibraryScanner(Registry()).ScanAsync(CancellationToken.None);

        Assert.Equal(["1207658924", "1423049311"], games.Select(g => g.GogGameId).Order(StringComparer.Ordinal));
        Assert.All(games, g =>
        {
            Assert.Equal(AppItemType.Game, g.Type);
            Assert.Equal(ScanSource.Gog, g.Source);
            Assert.Equal(GogLibraryScanner.GogPublisher, g.Publisher);
            Assert.Null(g.SteamAppId);
        });
        Assert.Contains(games, g => g is { GogGameId: "1423049311", DisplayName: "Cyberpunk 2077" }); // ID from sub-key name
    }

    [Fact]
    public async Task Never_reads_paths_executables_or_user_directories()
    {
        var registry = Registry();
        await new GogLibraryScanner(registry).ScanAsync(CancellationToken.None);

        Assert.Equal(["gameID", "gameName"], registry.ReadValueNames.Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task No_gog_install_yields_nothing()
    {
        Assert.Empty(await new GogLibraryScanner(new FakeRegistryReader()).ScanAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("1207658924", true)]
    [InlineData("1", true)]
    [InlineData("", false)]
    [InlineData("12a", false)]
    [InlineData("../../etc", false)]
    [InlineData("123456789012345678901", false)]
    public void Validates_public_game_ids(string id, bool expected)
    {
        Assert.Equal(expected, GogLibraryScanner.IsValidGameId(id));
    }
}
