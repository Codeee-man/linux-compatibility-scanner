using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Data;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Compatibility;

public sealed class LocalAppDatabaseResolverTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "lcc-db-" + Guid.NewGuid().ToString("N"));

    private static readonly AppDatabaseEntry[] Entries =
    [
        new() { Id = "tool-alpha", Name = "Tool Alpha", Aliases = ["Alpha Suite"], Status = CompatibilityStatus.Full, Notes = "Native.", SourceUrl = "https://example.org/alpha" },
        new() { Id = "tool-beta", Name = "Tool Beta", Aliases = ["Beta Pro", "Beta Pro 2025"], Status = CompatibilityStatus.Bad },
        new() { Id = "shared-one", Name = "Shared One", Aliases = ["Shared Thing 1.0"], Status = CompatibilityStatus.Partial },
        new() { Id = "shared-two", Name = "Shared Two", Aliases = ["Shared Thing 2.0"], Status = CompatibilityStatus.None },
    ];

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("Tool Alpha", "tool-alpha")]              // exact name
    [InlineData("tool alpha", "tool-alpha")]              // exact, case-insensitive
    [InlineData("Tool Alpha 3.2.1 (x64)", "tool-alpha")]  // normalized name (version + arch stripped)
    [InlineData("Tool Alpha™ v4", "tool-alpha")]          // trademark + v-version
    [InlineData("Alpha Suite", "tool-alpha")]             // exact alias
    [InlineData("Beta Pro 2025", "tool-beta")]            // exact alias with year
    [InlineData("Beta Pro 2026 (64-bit)", "tool-beta")]   // normalized alias
    public void Matches_by_priority_pipeline(string displayName, string expectedId)
    {
        Assert.Equal(expectedId, new LocalAppDatabaseResolver(Entries).FindMatch(displayName)?.Id);
    }

    [Theory]
    [InlineData("CS:GO")]
    [InlineData("English Tutor")]
    [InlineData("Microsoft 365 Family Safety")]
    [InlineData("Mozilla VPN")]
    [InlineData("AutoCAD LT Viewer Plugin")]
    public void Embedded_database_does_not_false_match_similar_names(string displayName)
    {
        Assert.Null(new LocalAppDatabaseResolver(AppDatabase.LoadEmbedded()).FindMatch(displayName));
    }

    [Theory]
    [InlineData("Tool Gamma")]
    [InlineData("Tool")]
    [InlineData("Alpha")]
    [InlineData("Tool Alphabet")]
    [InlineData("")]
    public void Non_matches_are_not_fuzzy_matched(string displayName)
    {
        Assert.Null(new LocalAppDatabaseResolver(Entries).FindMatch(displayName));
    }

    [Fact]
    public void Ambiguous_normalized_matches_are_rejected_but_exact_alias_wins()
    {
        var resolver = new LocalAppDatabaseResolver(Entries);

        Assert.Null(resolver.FindMatch("Shared Thing 3.0"));                 // normalizes to "shared thing" → 2 entries
        Assert.Equal("shared-two", resolver.FindMatch("Shared Thing 2.0")?.Id); // exact alias is unambiguous
    }

    [Fact]
    public void Resolve_maps_entry_fields_and_unknown_fallback()
    {
        var resolver = new LocalAppDatabaseResolver(Entries);

        var hit = resolver.Resolve(Apps.Registry("Tool Alpha 1.0"));
        Assert.Equal(CompatibilityStatus.Full, hit.Status);
        Assert.Equal("Native.", hit.Notes);
        Assert.Equal("https://example.org/alpha", hit.SourceUrl);
        Assert.Equal(CompatibilitySources.CommunityDatabase, hit.SourceName);
        Assert.Equal("tool-alpha", hit.MatchedEntryId);

        var miss = resolver.Resolve(Apps.Registry("Something Else"));
        Assert.Equal(CompatibilityStatus.Unknown, miss.Status);
        Assert.Null(miss.MatchedEntryId);
        Assert.Null(resolver.TryResolve(Apps.Registry("Something Else")));
    }

    [Theory]
    [InlineData("Google Chrome", "google-chrome")]
    [InlineData("Mozilla Firefox 126.0 (x64 en-US)", "mozilla-firefox")]
    [InlineData("Microsoft Visual Studio Code (User)", "visual-studio-code")]
    [InlineData("7-Zip 24.06 (x64)", "7-zip")]
    [InlineData("Notepad++ (64-bit x64)", "notepad-plus-plus")]
    [InlineData("Python 3.12.3 (64-bit)", "python")]
    [InlineData("PuTTY release 0.81 (64-bit)", "putty")]
    [InlineData("Oracle VM VirtualBox 7.0.18", "virtualbox")]
    [InlineData("Microsoft 365 Apps for enterprise - en-us", "microsoft-office")]
    [InlineData("Adobe Photoshop 2025", "adobe-photoshop")]
    [InlineData("NVIDIA GeForce Experience 3.27.0.120", "nvidia-app")]
    [InlineData("HWiNFO® 64 Version 8.00", "hwinfo")]
    [InlineData("OBS Studio", "obs-studio")]
    [InlineData("Riot Vanguard", "riot-vanguard")]
    // Localized (Czech, German, English) registry DisplayName strings
    [InlineData("Microsoft 365 Apps for enterprise - cs-cz", "microsoft-office")]
    [InlineData("Microsoft 365 Apps for business - de-de", "microsoft-office")]
    [InlineData("Microsoft 365 - de-de", "microsoft-office")]
    [InlineData("Microsoft 365 - en-us", "microsoft-office")]
    [InlineData("Microsoft Office Professional Plus 2021 - cs-cz", "microsoft-office")]
    [InlineData("Microsoft Office Professional Plus 2019 - en-us", "microsoft-office")]
    [InlineData("Microsoft Office Home and Business 2021 - de-de", "microsoft-office")]
    [InlineData("Mozilla Firefox (x64 cs)", "mozilla-firefox")]
    [InlineData("Mozilla Firefox (x64 en-US)", "mozilla-firefox")]
    [InlineData("Mozilla Firefox 133.0.3 (x64 de)", "mozilla-firefox")]
    [InlineData("Mozilla Thunderbird (x64 cs)", "mozilla-thunderbird")]
    [InlineData("Mozilla Thunderbird 128.5.2esr (x64 en-US)", "mozilla-thunderbird")]
    [InlineData("AutoCAD 2025 - Czech", "autodesk-autocad")]
    [InlineData("AutoCAD 2026 - English", "autodesk-autocad")]
    [InlineData("AutoCAD 2025 - Deutsch", "autodesk-autocad")]
    [InlineData("Git version 2.47.1", "git")]
    [InlineData("PuTTY release 0.81", "putty")]
    [InlineData("Adobe Photoshop 2024 - cs-cz", "adobe-photoshop")]
    [InlineData("Adobe Illustrator 2025", "adobe-illustrator")]
    [InlineData("SOLIDWORKS 2025 SP2.0", "solidworks")]
    // Real-world export names
    [InlineData("CurseForge 1.312.1-36055", "curseforge")]
    [InlineData("Streamlabs Desktop 1.16.3", "streamlabs-desktop")]
    [InlineData("Microsoft Build of OpenJDK 21.0.6+7 (x64)", "java-openjdk")]
    [InlineData("Java 8 Update 511 (64-bit)", "java-openjdk")]
    [InlineData("GnuWin32: Make-3.81", "gnu-make")]
    [InlineData("Paradox Launcher v2", "paradox-launcher")]
    [InlineData("Wargaming.net Game Center", "wargaming-net-game-center")]
    [InlineData("CCleaner 7", "ccleaner")]
    [InlineData("Sublime Text 4", "sublime-text")]
    public void Embedded_database_matches_realistic_registry_names(string displayName, string expectedId)
    {
        var resolver = new LocalAppDatabaseResolver(AppDatabase.LoadEmbedded());
        Assert.Equal(expectedId, resolver.FindMatch(displayName)?.Id);
    }

    [Fact]
    public void LoadDefault_uses_embedded_database_without_override()
    {
        Directory.CreateDirectory(_directory);
        var resolver = LocalAppDatabaseResolver.LoadDefault(_directory);

        Assert.Equal(AppDatabase.LoadEmbedded().Count, resolver.Entries.Count);
    }

    [Fact]
    public void LoadDefault_prefers_valid_local_override()
    {
        WriteOverride("""[{"id":"only-one","name":"Only One","aliases":["Only One"],"status":"Full"}]""");
        var resolver = LocalAppDatabaseResolver.LoadDefault(_directory);

        Assert.Equal("only-one", Assert.Single(resolver.Entries).Id);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""[{"id":"x","name":"X","aliases":["X"],"status":"Unknown"}]""")]
    [InlineData("""[{"id":"Bad Id","name":"X","aliases":["X"],"status":"Full"}]""")]
    [InlineData("""[{"id":"dup","name":"X","aliases":["X"],"status":"Full"},{"id":"dup","name":"Y","aliases":["Y"],"status":"Full"}]""")]
    [InlineData("""[{"id":"x","name":"X","aliases":[],"status":"Full"}]""")]
    public void LoadDefault_ignores_invalid_override_with_warning(string json)
    {
        WriteOverride(json);
        var log = new ScanLog();
        var events = new List<ScanLogEvent>();
        log.EventLogged += (_, e) => events.Add(e);

        var resolver = LocalAppDatabaseResolver.LoadDefault(_directory, log);

        Assert.Equal(AppDatabase.LoadEmbedded().Count, resolver.Entries.Count);
        Assert.Contains(events, e => e.Category == ScanLogCategory.Warning);
    }

    private void WriteOverride(string json)
    {
        var path = Path.Combine(_directory, LocalAppDatabaseResolver.OverrideRelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
    }
}
