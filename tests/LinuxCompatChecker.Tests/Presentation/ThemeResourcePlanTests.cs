using System.Text.RegularExpressions;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Theming;
using LinuxCompatChecker.Presentation.Theming;

namespace LinuxCompatChecker.Tests.Presentation;

public sealed partial class ThemeResourcePlanTests
{
    private static readonly string[] AccentTintedKeys =
        [ThemeKeys.AccentDimBrush, ThemeKeys.AccentBorderBrush, ThemeKeys.AccentDividerBrush, ThemeKeys.AccentSurfaceBrush];

    public static TheoryData<AccentPreset, FontPreset> AllCombinations()
    {
        var data = new TheoryData<AccentPreset, FontPreset>();
        foreach (var accent in Enum.GetValues<AccentPreset>())
        {
            foreach (var font in Enum.GetValues<FontPreset>())
            {
                data.Add(accent, font);
            }
        }

        return data;
    }

    private static string Hex(IReadOnlyDictionary<string, ThemeResourceValue> plan, string key) =>
        Assert.IsType<ColorResource>(plan[key]).Hex;

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void Every_theme_key_is_published_for_every_accent_and_font(AccentPreset accent, FontPreset font)
    {
        var plan = ThemeResourcePlan.Build(new AppSettings { AccentPreset = accent, FontPreset = font });
        var shades = ThemePalette.GetAccentShades(accent);

        Assert.Equal(ThemeKeys.All.Order(StringComparer.Ordinal), plan.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(ThemePalette.GetAccentHex(accent), Hex(plan, ThemeKeys.AccentBrush));
        Assert.Equal(shades.Dim, Hex(plan, ThemeKeys.AccentDimBrush));
        Assert.Equal(shades.Border, Hex(plan, ThemeKeys.AccentBorderBrush));
        Assert.Equal(shades.Divider, Hex(plan, ThemeKeys.AccentDividerBrush));
        Assert.Equal(shades.Surface, Hex(plan, ThemeKeys.AccentSurfaceBrush));
        Assert.Equal("#060806", Hex(plan, ThemeKeys.AccentForegroundBrush));
        Assert.Equal(ThemePalette.GetFontMetrics(font).Base, Assert.IsType<SizeResource>(plan[ThemeKeys.FontSizeBase]).Value);
        Assert.All(plan.Values.OfType<ColorResource>(), c => Assert.Matches("^#[0-9A-F]{6}$", c.Hex));
    }

    [Fact]
    public void Theme_keys_cover_all_design_system_roles()
    {
        // 2 base + 6 accent (accent, inverse, dim, border, divider, surface) + 5 status + 4 log + 5 typography
        Assert.Equal(22, ThemeKeys.All.Count);
        Assert.Equal(ThemeKeys.All.Count, ThemeKeys.All.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Cold_neutral_structural_keys_are_gone()
    {
        Assert.DoesNotContain("SurfaceBrush", ThemeKeys.All);
        Assert.DoesNotContain("DividerBrush", ThemeKeys.All);
        Assert.DoesNotContain("TextMutedBrush", ThemeKeys.All);
    }

    [Theory]
    [InlineData(AccentPreset.MatrixGreen, "#0A1B10", "#0C2A17", "#0E4122", "#168A45")]
    [InlineData(AccentPreset.VividOrange, "#19120C", "#28190F", "#402513", "#894722")]
    [InlineData(AccentPreset.Cyan, "#0A1A19", "#0C2728", "#0E3C40", "#167E89")]
    [InlineData(AccentPreset.Amber, "#19160A", "#28210C", "#40320E", "#896616")]
    [InlineData(AccentPreset.Silver, "#181A18", "#252726", "#3B3D3D", "#7D8082")]
    public void Accent_tinted_shades_are_derived_per_preset(AccentPreset accent, string surface, string divider, string border, string dim)
    {
        var plan = ThemeResourcePlan.Build(new AppSettings { AccentPreset = accent });

        Assert.Equal(surface, Hex(plan, ThemeKeys.AccentSurfaceBrush));
        Assert.Equal(divider, Hex(plan, ThemeKeys.AccentDividerBrush));
        Assert.Equal(border, Hex(plan, ThemeKeys.AccentBorderBrush));
        Assert.Equal(dim, Hex(plan, ThemeKeys.AccentDimBrush));
    }

    [Theory]
    [InlineData(AccentPreset.MatrixGreen)]
    [InlineData(AccentPreset.VividOrange)]
    [InlineData(AccentPreset.Cyan)]
    [InlineData(AccentPreset.Amber)]
    [InlineData(AccentPreset.Silver)]
    public void Shades_step_from_background_toward_accent(AccentPreset accent)
    {
        var plan = ThemeResourcePlan.Build(new AppSettings { AccentPreset = accent });
        var ladder = new[]
        {
            ThemeKeys.BackgroundBrush, ThemeKeys.AccentSurfaceBrush, ThemeKeys.AccentDividerBrush,
            ThemeKeys.AccentBorderBrush, ThemeKeys.AccentDimBrush, ThemeKeys.AccentBrush,
        }.Select(k => ThemePalette.GetRelativeLuminance(Hex(plan, k))).ToList();

        Assert.True(ladder.Zip(ladder.Skip(1)).All(p => p.First < p.Second), string.Join(" < ", ladder));
    }

    [Fact]
    public void Switching_accent_retints_every_structural_key()
    {
        var plans = Enum.GetValues<AccentPreset>()
            .Select(a => ThemeResourcePlan.Build(new AppSettings { AccentPreset = a }))
            .ToList();

        foreach (var key in AccentTintedKeys.Append(ThemeKeys.AccentBrush))
        {
            Assert.Equal(plans.Count, plans.Select(p => Hex(p, key)).Distinct().Count());
        }
    }

    [Fact]
    public void Semantic_status_log_and_base_colors_are_independent_of_the_accent()
    {
        var plans = Enum.GetValues<AccentPreset>()
            .Select(a => ThemeResourcePlan.Build(new AppSettings { AccentPreset = a }))
            .ToList();

        var expected = new Dictionary<string, string>
        {
            [ThemeKeys.StatusFullBrush] = "#00FF66",
            [ThemeKeys.StatusPartialBrush] = "#FFB000",
            [ThemeKeys.StatusBadBrush] = "#FF6B1A",
            [ThemeKeys.StatusNoneBrush] = "#FF4444",
            [ThemeKeys.StatusUnknownBrush] = "#555E55",
            [ThemeKeys.LogInfoBrush] = "#78808A",
            [ThemeKeys.LogSuccessBrush] = "#00FF66",
            [ThemeKeys.LogWarningBrush] = "#FFB000",
            [ThemeKeys.LogErrorBrush] = "#FF4444",
            [ThemeKeys.BackgroundBrush] = "#080A08",
            [ThemeKeys.TextPrimaryBrush] = "#D6DCD6",
            [ThemeKeys.AccentForegroundBrush] = "#060806",
        };

        foreach (var plan in plans)
        {
            foreach (var (key, hex) in expected)
            {
                Assert.Equal(hex, Hex(plan, key));
            }
        }
    }

    [Theory]
    [InlineData(AccentPreset.MatrixGreen, "#00FF66")]
    [InlineData(AccentPreset.VividOrange, "#FF6B1A")]
    [InlineData(AccentPreset.Cyan, "#00E5FF")]
    [InlineData(AccentPreset.Amber, "#FFB000")]
    [InlineData(AccentPreset.Silver, "#E4E8EF")]
    public void Accent_brush_follows_the_preset(AccentPreset accent, string hex)
    {
        Assert.Equal(hex, Hex(ThemeResourcePlan.Build(new AppSettings { AccentPreset = accent }), ThemeKeys.AccentBrush));
    }

    [Fact]
    public void Inverse_text_on_solid_accent_is_readable_for_every_preset()
    {
        foreach (var accent in Enum.GetValues<AccentPreset>())
        {
            var light = ThemePalette.GetRelativeLuminance(ThemePalette.GetAccentHex(accent));
            var dark = ThemePalette.GetRelativeLuminance(ThemePalette.AccentForeground);
            Assert.True((light + 0.05) / (dark + 0.05) >= 7, $"{accent} contrast too low");
        }
    }

    [Fact]
    public void Fonts_map_to_bundled_vt323_mono_and_sans()
    {
        var vt = Assert.IsType<FontResource>(ThemeResourcePlan.Build(new AppSettings { FontPreset = FontPreset.VT323 })[ThemeKeys.FontFamily]);
        var mono = Assert.IsType<FontResource>(ThemeResourcePlan.Build(new AppSettings { FontPreset = FontPreset.Mono })[ThemeKeys.FontFamily]);
        var sansPlan = ThemeResourcePlan.Build(new AppSettings { FontPreset = FontPreset.Sans });
        var sans = Assert.IsType<FontResource>(sansPlan[ThemeKeys.FontFamily]);
        var sansLog = Assert.IsType<FontResource>(sansPlan[ThemeKeys.LogFontFamily]);

        Assert.True(vt.UseBundledVt323);
        Assert.False(mono.UseBundledVt323);
        Assert.StartsWith("Consolas", mono.FallbackStack, StringComparison.Ordinal);
        Assert.StartsWith("Segoe UI", sans.FallbackStack, StringComparison.Ordinal);
        Assert.StartsWith("Consolas", sansLog.FallbackStack, StringComparison.Ordinal); // LOG stays monospace
    }

    [Fact]
    public void Theme_xaml_design_time_defaults_match_the_matrix_green_plan()
    {
        var theme = File.ReadAllText(Path.Combine(XamlDesignSystemTests.RepoRoot, "src", "LinuxCompatChecker.App", "Themes", "Theme.xaml"));
        var plan = ThemeResourcePlan.Build(AppSettings.Default);

        foreach (var (key, value) in plan)
        {
            if (value is ColorResource color)
            {
                var match = Regex.Match(theme, $@"x:Key=""{key}"" Color=""(#[0-9A-Fa-f]{{6}})""");
                Assert.True(match.Success, $"No design-time default for {key}");
                Assert.Equal(color.Hex, match.Groups[1].Value.ToUpperInvariant());
            }
        }
    }
}
