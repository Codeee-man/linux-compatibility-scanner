using System.Text.Json;
using System.Text.RegularExpressions;
using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Data;
using LinuxCompatChecker.Core.Models;

namespace LinuxCompatChecker.Tests;

public sealed partial class AppsDbTests
{
    private static readonly CompatibilityStatus[] CuratedStatuses =
        [CompatibilityStatus.Full, CompatibilityStatus.Partial, CompatibilityStatus.Bad, CompatibilityStatus.None];

    private static IReadOnlyList<AppDatabaseEntry> LoadDb() => AppDatabase.Parse(TestData.ReadAppsDb());

    [Fact]
    public void Deserializes_baseline_of_about_one_hundred_entries()
    {
        var entries = LoadDb();
        Assert.InRange(entries.Count, 130, 180);
    }

    [Fact]
    public void Entries_are_sorted_alphabetically_by_id()
    {
        var ids = LoadDb().Select(e => e.Id).ToList();
        Assert.Equal(ids.Order(StringComparer.Ordinal), ids);
    }

    [Fact]
    public void No_name_or_alias_conflicts_across_entries()
    {
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        var conflicts = new List<string>();

        foreach (var entry in LoadDb())
        {
            var keys = entry.Aliases.Append(entry.Name)
                .SelectMany(n => new[] { NameNormalizer.NormalizeExact(n), NameNormalizer.Normalize(n) })
                .Where(k => k.Length > 0)
                .Distinct(StringComparer.Ordinal);

            foreach (var key in keys)
            {
                if (owners.TryGetValue(key, out var owner) && owner != entry.Id)
                {
                    conflicts.Add($"'{key}': {owner} vs {entry.Id}");
                }

                owners.TryAdd(key, entry.Id);
            }
        }

        Assert.Empty(conflicts);
    }

    [Theory]
    // Desktop apps only: a web app / PWA or third-party alternative never raises a status above None.
    [InlineData("whatsapp", CompatibilityStatus.None)]
    [InlineData("notion", CompatibilityStatus.None)]
    [InlineData("microsoft-teams", CompatibilityStatus.None)]
    [InlineData("google-drive", CompatibilityStatus.None)]
    [InlineData("microsoft-onedrive", CompatibilityStatus.None)]
    // Unusable Windows-only / broken under Wine
    [InlineData("adobe-photoshop", CompatibilityStatus.None)]
    [InlineData("adobe-illustrator", CompatibilityStatus.None)]
    [InlineData("adobe-acrobat-reader", CompatibilityStatus.None)]
    [InlineData("microsoft-office", CompatibilityStatus.None)]
    [InlineData("sharex", CompatibilityStatus.None)]
    [InlineData("greenshot", CompatibilityStatus.None)]
    [InlineData("autohotkey", CompatibilityStatus.None)]
    [InlineData("everything", CompatibilityStatus.None)]
    [InlineData("wiztree", CompatibilityStatus.None)]
    [InlineData("msi-afterburner", CompatibilityStatus.None)]
    // Other corrections
    [InlineData("discord", CompatibilityStatus.Full)]
    [InlineData("ableton-live", CompatibilityStatus.Bad)]
    [InlineData("treesize-free", CompatibilityStatus.Bad)]
    // Additional launchers, tools and utilities
    [InlineData("curseforge", CompatibilityStatus.Full)]
    [InlineData("java-openjdk", CompatibilityStatus.Full)]
    [InlineData("zen-browser", CompatibilityStatus.Full)]
    [InlineData("nextdns", CompatibilityStatus.Partial)]
    [InlineData("vortex", CompatibilityStatus.Partial)]
    [InlineData("ccleaner", CompatibilityStatus.None)]
    [InlineData("streamlabs-desktop", CompatibilityStatus.None)]
    [InlineData("proton-drive", CompatibilityStatus.None)]
    [InlineData("gog-galaxy", CompatibilityStatus.Bad)]
    // Community build of the same upstream open-source codebase counts as the app itself (unofficial)
    [InlineData("github-desktop", CompatibilityStatus.Partial)]
    public void Rating_policy_corrections_are_applied(string id, CompatibilityStatus expected)
    {
        Assert.Equal(expected, LoadDb().Single(e => e.Id == id).Status);
    }

    [Theory]
    [InlineData("Driver Installer")]
    [InlineData("Driver Installer 1.4.0")]
    [InlineData("Driver Installer (x64)")]
    public void Driver_installer_resolves_as_full_with_its_official_page(string displayName)
    {
        var match = new LocalAppDatabaseResolver(AppDatabase.LoadEmbedded()).FindMatch(displayName);

        Assert.NotNull(match);
        Assert.Equal("driver-installer", match.Id);
        Assert.Equal(CompatibilityStatus.Full, match.Status);
        Assert.Equal("https://github.com/Codeee-man/driver-installer", match.SourceUrl);
    }

    [Theory]
    [InlineData("wallpaper-engine")]
    [InlineData("valorant")]
    [InlineData("league-of-legends")]
    public void Individual_store_games_are_not_in_the_database(string id)
    {
        // Steam / GOG / Epic Games titles are verified through their platforms (ProtonDB, GOG catalog,
        // AreWeAntiCheatYet), never through the community database.
        Assert.DoesNotContain(LoadDb(), e => e.Id == id);
    }

    [Theory]
    [InlineData("steam")]
    [InlineData("gog-galaxy")]
    [InlineData("epic-games-launcher")]
    [InlineData("ea-app")]
    [InlineData("ubisoft-connect")]
    [InlineData("battle-net")]
    [InlineData("paradox-launcher")]
    [InlineData("riot-client")]
    [InlineData("wargaming-net-game-center")]
    public void Desktop_game_launchers_stay_in_the_database(string id)
    {
        Assert.Contains(LoadDb(), e => e.Id == id);
    }

    [Fact]
    public void Database_entries_do_not_reference_store_game_ids()
    {
        foreach (var entry in LoadDb())
        {
            Assert.DoesNotMatch(@"(?i)\b(?:Steam\s*App\s*ID|AppID|GOG\s*(?:game\s*)?ID)\b", entry.Notes ?? string.Empty);
        }
    }

    [Fact]
    public void Personal_or_niche_tools_are_not_in_the_database()
    {
        var names = LoadDb().SelectMany(e => e.Aliases.Append(e.Name)).ToList();
        foreach (var excluded in new[] { "AMS2CM" })
        {
            Assert.DoesNotContain(names, n => n.Contains(excluded, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Afterburner_notes_recommend_maintained_tools()
    {
        var notes = LoadDb().Single(e => e.Id == "msi-afterburner").Notes!;

        Assert.DoesNotContain("GreenWithEnvy", notes, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LACT", notes, StringComparison.Ordinal);
        Assert.Contains("CoreCtrl", notes, StringComparison.Ordinal);
        Assert.Contains("MangoHud", notes, StringComparison.Ordinal);
    }

    [Fact]
    public void Aliases_are_locale_neutral()
    {
        Assert.All(LoadDb(), e => Assert.All(e.Aliases, a =>
        {
            Assert.DoesNotMatch(@"\s-\s[a-z]{2}-[a-z]{2}$", a);
            Assert.DoesNotMatch(@"\((?:x64|x86)\s[a-z]{2}(?:-[A-Za-z]{2})?\)", a);
            Assert.DoesNotMatch(@"\s-\s(?:English|Czech|German|Deutsch)$", a);
        }));
    }

    [Fact]
    public void Aliases_are_unique_within_each_entry()
    {
        Assert.All(LoadDb(), e =>
            Assert.Equal(e.Aliases.Count, e.Aliases.Distinct(StringComparer.OrdinalIgnoreCase).Count()));
    }

    [Fact]
    public void Every_entry_has_concise_notes()
    {
        Assert.All(LoadDb(), e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Notes), $"'{e.Id}' has no notes.");
            Assert.True(e.Notes!.Length <= 300, $"'{e.Id}' notes are too long.");
        });
    }

    [Fact]
    public void Source_urls_use_https()
    {
        Assert.All(LoadDb().Where(e => e.SourceUrl is not null), e =>
            Assert.StartsWith("https://", e.SourceUrl, StringComparison.Ordinal));
    }

    [Fact]
    public void Every_entry_matches_itself_through_the_resolver()
    {
        var resolver = new LocalAppDatabaseResolver(LoadDb());
        Assert.All(LoadDb(), e =>
        {
            Assert.Equal(e.Id, resolver.FindMatch(e.Name)?.Id);
            Assert.All(e.Aliases, a => Assert.Equal(e.Id, resolver.FindMatch(a)?.Id));
        });
    }

    [Fact]
    public void Ids_are_unique()
    {
        var duplicates = LoadDb()
            .GroupBy(e => e.Id, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();

        Assert.Empty(duplicates);
    }

    [Fact]
    public void Ids_are_kebab_case()
    {
        var invalid = LoadDb().Select(e => e.Id).Where(id => !KebabCaseRegex().IsMatch(id)).ToList();
        Assert.Empty(invalid);
    }

    [Fact]
    public void Names_are_not_blank()
    {
        Assert.All(LoadDb(), e => Assert.False(string.IsNullOrWhiteSpace(e.Name), $"'{e.Id}' has a blank name."));
    }

    [Fact]
    public void Aliases_are_non_empty_and_not_blank()
    {
        Assert.All(LoadDb(), e =>
        {
            Assert.NotNull(e.Aliases);
            Assert.NotEmpty(e.Aliases);
            Assert.All(e.Aliases, a => Assert.False(string.IsNullOrWhiteSpace(a), $"'{e.Id}' has a blank alias."));
        });
    }

    [Fact]
    public void Statuses_are_curated_tiers_only_and_never_unknown()
    {
        Assert.All(LoadDb(), e => Assert.Contains(e.Status, CuratedStatuses));
        Assert.DoesNotContain(LoadDb(), e => e.Status == CompatibilityStatus.Unknown);
    }

    [Fact]
    public void Baseline_covers_all_four_curated_tiers()
    {
        var counts = LoadDb().GroupBy(e => e.Status).ToDictionary(g => g.Key, g => g.Count());
        Assert.All(CuratedStatuses, s => Assert.True(counts.GetValueOrDefault(s) >= 5, $"Too few '{s}' entries."));
    }

    [Fact]
    public void Source_urls_are_absolute_http_urls()
    {
        Assert.All(LoadDb().Where(e => e.SourceUrl is not null), e =>
        {
            Assert.True(Uri.TryCreate(e.SourceUrl, UriKind.Absolute, out var uri), $"'{e.Id}' has an invalid sourceUrl.");
            Assert.True(uri!.Scheme is "http" or "https", $"'{e.Id}' sourceUrl must be http(s).");
        });
    }

    [Fact]
    public void Status_strings_match_enum_names_exactly()
    {
        using var doc = JsonDocument.Parse(TestData.ReadAppsDb());
        var allowed = CuratedStatuses.Select(s => s.ToString()).ToHashSet(StringComparer.Ordinal);

        Assert.All(doc.RootElement.EnumerateArray(), e => Assert.Contains(e.GetProperty("status").GetString()!, allowed));
    }

    [Fact]
    public void Integer_status_values_are_rejected()
    {
        const string json = """[{"id":"x","name":"X","aliases":["X"],"status":1}]""";
        Assert.ThrowsAny<JsonException>(() => AppDatabase.Parse(json));
    }

    [Fact]
    public void Embedded_database_matches_repository_file()
    {
        Assert.Equal(LoadDb(), AppDatabase.LoadEmbedded(), new EntryComparer());
    }

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex KebabCaseRegex();

    private sealed class EntryComparer : IEqualityComparer<AppDatabaseEntry>
    {
        public bool Equals(AppDatabaseEntry? x, AppDatabaseEntry? y) =>
            x is not null && y is not null
            && x with { Aliases = [] } == y with { Aliases = [] }
            && x.Aliases.SequenceEqual(y.Aliases);

        public int GetHashCode(AppDatabaseEntry obj) => obj.Id.GetHashCode(StringComparison.Ordinal);
    }
}
