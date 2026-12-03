using LinuxCompatChecker.Core.Scanning;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Scanning;

public sealed class ScanResultDeduplicatorTests
{
    [Fact]
    public void Prefers_steam_entry_and_keeps_registry_publisher()
    {
        var result = ScanResultDeduplicator.Deduplicate(
        [
            Apps.Registry("ELDEN RING", "FromSoftware Inc.", "1.12"),
            Apps.Steam(1245620, "ELDEN RING"),
        ]);

        var merged = Assert.Single(result);
        Assert.Equal(1245620, merged.SteamAppId);
        Assert.Equal(ScanSource.Steam, merged.Source);
        Assert.Equal("FromSoftware Inc.", merged.Publisher);
        Assert.Equal("1.12", merged.Version);
    }

    [Fact]
    public void Merges_by_normalized_name_across_hives_and_versions()
    {
        var result = ScanResultDeduplicator.Deduplicate(
        [
            Apps.Registry("Notepad++ (64-bit x64)", "Notepad++ Team"),
            Apps.Registry("Notepad++ (32-bit x86)"),
            Apps.Registry("NOTEPAD++"),
            Apps.Registry("Google Chrome"),
        ]);

        Assert.Equal(["Notepad++ (64-bit x64)", "Google Chrome"], result.Select(a => a.DisplayName));
    }

    [Fact]
    public void Distinct_steam_app_ids_are_never_merged()
    {
        var result = ScanResultDeduplicator.Deduplicate(
        [
            Apps.Steam(1, "Same Name"),
            Apps.Steam(2, "Same Name"),
            Apps.Registry("Same Name"),
        ]);

        Assert.Equal(2, result.Count);
        Assert.Equal([1, 2], result.Select(a => a.SteamAppId!.Value));
    }

    [Fact]
    public void Prefers_gog_entry_over_registry_and_keeps_registry_version()
    {
        var result = ScanResultDeduplicator.Deduplicate(
        [
            Apps.Registry("Cyberpunk 2077", "GOG.com", "2.12"),
            Apps.Gog("1423049311", "Cyberpunk 2077"),
        ]);

        var merged = Assert.Single(result);
        Assert.Equal(ScanSource.Gog, merged.Source);
        Assert.Equal("1423049311", merged.GogGameId);
        Assert.Equal("2.12", merged.Version);
    }

    [Fact]
    public void Steam_wins_over_gog_and_distinct_gog_ids_are_kept_apart()
    {
        var steamAndGog = ScanResultDeduplicator.Deduplicate([Apps.Gog("1", "Same Game"), Apps.Steam(42, "Same Game")]);
        Assert.Equal(42, Assert.Single(steamAndGog).SteamAppId);

        var twoGog = ScanResultDeduplicator.Deduplicate([Apps.Gog("1", "Same Game"), Apps.Gog("2", "Same Game")]);
        Assert.Equal(2, twoGog.Count);
    }

    [Fact]
    public void Different_names_are_kept()
    {
        var result = ScanResultDeduplicator.Deduplicate([Apps.Registry("Dota 2"), Apps.Registry("Dota Underlords")]);
        Assert.Equal(2, result.Count);
    }
}
