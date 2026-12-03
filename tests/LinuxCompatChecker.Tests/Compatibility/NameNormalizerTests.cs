using LinuxCompatChecker.Core.Compatibility;

namespace LinuxCompatChecker.Tests.Compatibility;

public sealed class NameNormalizerTests
{
    [Theory]
    [InlineData("Mozilla Firefox (x64 en-US)", "mozilla firefox")]
    [InlineData("Mozilla Firefox 125.0.1 (x64 en-US)", "mozilla firefox")]
    [InlineData("7-Zip 24.06 (x64)", "7-zip")]
    [InlineData("Notepad++ (64-bit x64)", "notepad++")]
    [InlineData("WinRAR 7.01 (64-bit)", "winrar")]
    [InlineData("Python 3.12.3 (64-bit)", "python")]
    [InlineData("Krita (x64) 5.2.2", "krita")]
    [InlineData("Wireshark 4.2.5 x64", "wireshark")]
    [InlineData("PowerShell 7-x64", "powershell 7")]
    [InlineData("Opera Stable 105.0.4970.21", "opera stable")]
    [InlineData("foobar2000 v2.1.5", "foobar2000")]
    [InlineData("TreeSize Free V4.7.1 (64 bit)", "treesize free")]
    [InlineData("Git version 2.43.0", "git")]
    [InlineData("PuTTY release 0.81 (64-bit)", "putty")]
    [InlineData("HWiNFO® 64 Version 8.00", "hwinfo 64")]
    [InlineData("Adobe Photoshop 2024", "adobe photoshop")]
    [InlineData("Sublime Text Build 4169", "sublime text")]
    [InlineData("SOLIDWORKS 2024 SP1.0", "solidworks")]
    [InlineData("OpenVPN 2.6.10-I001 amd64", "openvpn")]
    [InlineData("Microsoft Visual Studio Code (User)", "microsoft visual studio code")]
    [InlineData("Microsoft 365 Apps for enterprise - en-us", "microsoft 365 apps for enterprise")]
    [InlineData("Microsoft® Office™", "microsoft office")]
    [InlineData("  Google   Chrome  ", "google chrome")]
    public void Normalizes_display_names(string input, string expected)
    {
        Assert.Equal(expected, NameNormalizer.Normalize(input));
    }

    [Theory]
    [InlineData("Microsoft 365")]
    [InlineData("Dota 2")]
    [InlineData("Half-Life 2")]
    [InlineData("Counter-Strike 2")]
    [InlineData("Fallout 4")]
    [InlineData("Paint.NET")]
    [InlineData("Battle.net")]
    public void Does_not_over_strip_single_word_titles_with_numbers(string input)
    {
        Assert.Equal(input.ToLowerInvariant(), NameNormalizer.Normalize(input));
    }

    [Fact]
    public void Clean_preserves_casing_and_strips_locale()
    {
        Assert.Equal("Microsoft 365 Apps for enterprise", NameNormalizer.Clean("Microsoft 365 Apps for enterprise - cs-cz"));
        Assert.Equal("AutoCAD", NameNormalizer.Clean("AutoCAD 2025 - Czech"));
    }

    [Theory]
    // Trailing locale codes
    [InlineData("Microsoft 365 Apps for enterprise - cs-cz", "microsoft 365 apps for enterprise")]
    [InlineData("Microsoft 365 Apps for enterprise - en-us", "microsoft 365 apps for enterprise")]
    [InlineData("Microsoft 365 - de-de", "microsoft 365")]
    [InlineData("Microsoft 365 - fr-fr", "microsoft 365")]
    [InlineData("Microsoft Office Professional Plus 2021 - cs-cz", "microsoft office professional plus")]
    [InlineData("Microsoft Office Home and Business 2019 - de-de", "microsoft office home and business")]
    [InlineData("Some App - pt-BR", "some app")]
    [InlineData("Some App - zh-Hans", "some app")]
    [InlineData("Some App - es-419", "some app")]
    // Parenthesized locale codes
    [InlineData("Some App (en-US)", "some app")]
    [InlineData("Some App (cs-CZ)", "some app")]
    [InlineData("Some App (pt-BR) 2.1", "some app")]
    [InlineData("Some App (zh-CN)", "some app")]
    // Locale codes inside architecture parentheses
    [InlineData("Mozilla Firefox (x64 cs)", "mozilla firefox")]
    [InlineData("Mozilla Firefox (x64 en-US)", "mozilla firefox")]
    [InlineData("Mozilla Firefox 133.0.3 (x64 de)", "mozilla firefox")]
    [InlineData("Mozilla Thunderbird (x64 cs)", "mozilla thunderbird")]
    [InlineData("Mozilla Thunderbird 128.5.2esr (x86 de)", "mozilla thunderbird")]
    [InlineData("Some App (64-bit cs-CZ)", "some app")]
    // Installer language markers
    [InlineData("AutoCAD 2025 - Czech", "autocad")]
    [InlineData("AutoCAD 2026 - English", "autocad")]
    [InlineData("AutoCAD 2025 - Čeština", "autocad")]
    [InlineData("AutoCAD 2025 - Deutsch", "autocad")]
    [InlineData("Some App - Français", "some app")]
    [InlineData("Some App - Simplified Chinese", "some app")]
    [InlineData("Some App - Traditional Chinese", "some app")]
    [InlineData("Some App - English (United States)", "some app")]
    [InlineData("Some App (English)", "some app")]
    [InlineData("Some App (Czech) 3.0", "some app")]
    [InlineData("Some App 4.2 - Polski", "some app")]
    // Version keywords
    [InlineData("Git version 2.47.1", "git")]
    [InlineData("PuTTY release 0.81", "putty")]
    [InlineData("PuTTY release 0.81 (64-bit)", "putty")]
    [InlineData("Telegram Desktop version 5.9.0", "telegram desktop")]
    public void Strips_locale_language_and_version_markers(string input, string expected)
    {
        Assert.Equal(expected, NameNormalizer.Normalize(input));
    }

    [Theory]
    [InlineData("CS:GO", "cs:go")]
    [InlineData("Re:Zero", "re:zero")]
    [InlineData("AC/DC", "ac/dc")]
    [InlineData("De-Esser", "de-esser")]
    [InlineData("English Tutor", "english tutor")]
    [InlineData("Wi-Fi Analyzer", "wi-fi analyzer")]
    [InlineData("X: Beyond the Frontier", "x beyond the frontier")]
    [InlineData("German Truck Simulator", "german truck simulator")]
    [InlineData("Czech Republic Map Pack", "czech republic map pack")]
    [InlineData("Learn English Pro", "learn english pro")]
    [InlineData("Microsoft 365", "microsoft 365")]
    [InlineData("Cyberpunk 2077", "cyberpunk 2077")]
    [InlineData("Battlefield 2042", "battlefield 2042")]
    [InlineData("Anno 1800", "anno 1800")]
    [InlineData("Git Extensions", "git extensions")]
    [InlineData("Release Notes Viewer", "release notes viewer")]
    public void Does_not_over_strip_ordinary_names(string input, string expected)
    {
        Assert.Equal(expected, NameNormalizer.Normalize(input));
    }

    [Theory]
    // Sequel / season numbers are kept
    [InlineData("Master of Orion 2", "master of orion 2")]
    [InlineData("Portal 2", "portal 2")]
    [InlineData("Half-Life 2", "half-life 2")]
    [InlineData("Diablo 4", "diablo 4")]
    [InlineData("Sublime Text 4", "sublime text 4")]
    [InlineData("Heroes of Might and Magic 3", "heroes of might and magic 3")]
    [InlineData("Final Fantasy VII", "final fantasy vii")]
    [InlineData("Civilization VI", "civilization vi")]
    // ...unless a version keyword precedes them
    [InlineData("Some Tool version 2", "some tool")]
    [InlineData("Some Tool Release 3", "some tool")]
    [InlineData("Some Tool Update 4", "some tool")]
    // Hyphen-attached versions and semver build/prerelease metadata
    [InlineData("CurseForge 1.312.1-36055", "curseforge")]
    [InlineData("Streamlabs Desktop 1.16.3", "streamlabs desktop")]
    [InlineData("Microsoft Build of OpenJDK 21.0.6+7 (x64)", "microsoft build of openjdk")]
    [InlineData("GnuWin32: Make-3.81", "gnuwin32 make")]
    [InlineData("Java 8 Update 511 (64-bit)", "java 8")]
    [InlineData("Some Tool 2.0.0-beta.1+build.5", "some tool")]
    [InlineData("Some Tool-v2.1.3", "some tool")]
    // Large plain numbers still read as versions when two words remain
    [InlineData("FL Studio 21", "fl studio")]
    public void Keeps_sequels_and_strips_version_tails(string input, string expected)
    {
        Assert.Equal(expected, NameNormalizer.Normalize(input));
    }

    [Theory]
    [InlineData("CurseForge 1.312.1-36055", "CurseForge")]
    [InlineData("Streamlabs Desktop 1.16.3", "Streamlabs Desktop")]
    [InlineData("Microsoft Build of OpenJDK 21.0.6+7 (x64)", "Microsoft Build of OpenJDK")]
    [InlineData("GnuWin32: Make-3.81", "GnuWin32: Make")]
    [InlineData("Java 8 Update 511 (64-bit)", "Java 8")]
    [InlineData("Master of Orion 2", "Master of Orion 2")]
    public void Clean_export_names_keep_casing_and_punctuation(string input, string expected)
    {
        Assert.Equal(expected, NameNormalizer.Clean(input));
    }

    [Theory]
    [InlineData("AC-130 Gunship", "ac-130 gunship")]
    [InlineData("Wi-Fi 6 Analyzer", "wi-fi 6 analyzer")]
    [InlineData("Re:Zero", "re:zero")]
    [InlineData("CS:GO", "cs:go")]
    public void Hyphen_and_colon_rules_do_not_over_strip(string input, string expected)
    {
        Assert.Equal(expected, NameNormalizer.Normalize(input));
    }

    [Fact]
    public void Clean_preserves_casing()
    {
        Assert.Equal("Notepad++", NameNormalizer.Clean("Notepad++ (64-bit x64)"));
        Assert.Equal("UltiMaker Cura", NameNormalizer.Clean("UltiMaker Cura 5.7.2"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_input_normalizes_to_empty(string? input)
    {
        Assert.Equal(string.Empty, NameNormalizer.Normalize(input));
        Assert.Equal(string.Empty, NameNormalizer.NormalizeExact(input));
    }

    [Fact]
    public void Exact_normalization_only_trims_and_lowercases()
    {
        Assert.Equal("notepad++ (64-bit x64)", NameNormalizer.NormalizeExact("  Notepad++   (64-bit x64) "));
    }
}
