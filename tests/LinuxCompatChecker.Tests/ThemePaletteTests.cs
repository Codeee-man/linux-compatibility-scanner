using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Theming;

namespace LinuxCompatChecker.Tests;

public sealed class ThemePaletteTests
{
    [Theory]
    [InlineData(AccentPreset.MatrixGreen, "#00FF66", "Matrix Green")]
    [InlineData(AccentPreset.VividOrange, "#FF6B1A", "Vivid Orange")]
    [InlineData(AccentPreset.Cyan, "#00E5FF", "Cyan")]
    [InlineData(AccentPreset.Amber, "#FFB000", "Amber")]
    [InlineData(AccentPreset.Silver, "#E4E8EF", "Silver")]
    public void Accent_presets_match_design_system(AccentPreset preset, string hex, string name)
    {
        Assert.Equal(hex, ThemePalette.GetAccentHex(preset));
        Assert.Equal(name, ThemePalette.GetDisplayName(preset));
    }

    [Theory]
    [InlineData(CompatibilityStatus.Full, "#00FF66", "FULL")]
    [InlineData(CompatibilityStatus.Partial, "#FFB000", "PARTIAL")]
    [InlineData(CompatibilityStatus.Bad, "#FF6B1A", "BAD")]
    [InlineData(CompatibilityStatus.None, "#FF4444", "NONE")]
    [InlineData(CompatibilityStatus.Unknown, "#555E55", "UNKNOWN")]
    public void Status_colors_are_semantic_and_accent_independent(CompatibilityStatus status, string hex, string label)
    {
        Assert.Equal(hex, ThemePalette.GetStatusHex(status));
        Assert.Equal(label, ThemePalette.GetStatusLabel(status));
    }

    [Fact]
    public void Vt323_is_enlarged_relative_to_other_presets()
    {
        var vt = ThemePalette.GetFontMetrics(FontPreset.VT323);
        Assert.True(vt.Base > ThemePalette.GetFontMetrics(FontPreset.Mono).Base);
        Assert.True(vt.Base > ThemePalette.GetFontMetrics(FontPreset.Sans).Base);
    }

    [Fact]
    public void Font_stacks_follow_design_system()
    {
        Assert.StartsWith("Consolas", ThemePalette.GetFontFallbackStack(FontPreset.Mono), StringComparison.Ordinal);
        Assert.Contains("JetBrains Mono", ThemePalette.GetFontFallbackStack(FontPreset.Mono), StringComparison.Ordinal);
        Assert.StartsWith("Segoe UI", ThemePalette.GetFontFallbackStack(FontPreset.Sans), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("#000000", "#FFFFFF", 0, "#000000")]
    [InlineData("#000000", "#FFFFFF", 1, "#FFFFFF")]
    [InlineData("#000000", "#FFFFFF", 0.5, "#808080")]
    [InlineData("#080A08", "#00FF66", 0.25, "#064720")]
    public void Mix_blends_linearly(string from, string to, double amount, string expected)
    {
        Assert.Equal(expected, ThemePalette.Mix(from, to, amount));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    public void Mix_rejects_out_of_range_amounts(double amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ThemePalette.Mix("#000000", "#FFFFFF", amount));
    }

    [Theory]
    [InlineData("00FF66")]
    [InlineData("#0F6")]
    [InlineData("#GG0000")]
    public void Mix_rejects_malformed_colors(string hex)
    {
        Assert.ThrowsAny<FormatException>(() => ThemePalette.Mix(hex, "#FFFFFF", 0.5));
    }

    [Fact]
    public void Desaturate_pulls_toward_mid_gray()
    {
        Assert.Equal("#20DF6D", ThemePalette.Desaturate("#00FF66", 0.25));
        Assert.Equal("#808080", ThemePalette.Desaturate("#00FF66", 1));
    }

    [Fact]
    public void Title_is_larger_than_body_for_every_font()
    {
        foreach (var font in Enum.GetValues<FontPreset>())
        {
            var metrics = ThemePalette.GetFontMetrics(font);
            Assert.True(metrics.Title >= metrics.Base * 1.5, $"{font} title not prominent enough");
        }
    }
}
