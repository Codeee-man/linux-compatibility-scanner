using System.Text.RegularExpressions;
using LinuxCompatChecker.Presentation.Theming;

namespace LinuxCompatChecker.Tests.Presentation;

/// <summary>Static audit of every XAML file against the Flat Dark Terminal design system rules in CLAUDE.md.</summary>
public sealed partial class XamlDesignSystemTests
{
    internal static readonly string RepoRoot = FindRepoRoot();

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "LinuxCompatChecker.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root not found.");
    }

    private static IReadOnlyList<string> XamlPaths() =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot, "src"), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoRoot, f))
            .Order(StringComparer.Ordinal)
            .ToList();

    public static TheoryData<string> XamlFiles()
    {
        var data = new TheoryData<string>();
        foreach (var file in XamlPaths())
        {
            data.Add(file);
        }

        return data;
    }

    private static string Read(string relativePath) => File.ReadAllText(Path.Combine(RepoRoot, relativePath));

    [Fact]
    public void Expected_views_exist()
    {
        var files = XamlPaths().Select(Path.GetFileName).ToList();
        Assert.Contains("MainWindow.xaml", files);
        Assert.Contains("SettingsWindow.xaml", files);
        Assert.Contains("Theme.xaml", files);
    }

    [Theory]
    [MemberData(nameof(XamlFiles))]
    public void No_glow_blur_shadow_or_gradient(string file)
    {
        var xaml = Read(file);
        foreach (var banned in new[] { "DropShadowEffect", "BlurEffect", "LinearGradientBrush", "RadialGradientBrush", "DropShadowBitmapEffect", "OuterGlowBitmapEffect", "BitmapEffect", "Effect=" })
        {
            Assert.DoesNotContain(banned, xaml, StringComparison.Ordinal);
        }

        Assert.DoesNotMatch(@"HasDropShadow=""True""|Property=""HasDropShadow""\s+Value=""True""", xaml);
    }

    [Theory]
    [MemberData(nameof(XamlFiles))]
    public void Corner_radius_is_at_most_two(string file)
    {
        foreach (Match match in CornerRadiusRegex().Matches(Read(file)))
        {
            var values = match.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries).Select(double.Parse);
            Assert.All(values, v => Assert.InRange(v, 0, 2));
        }
    }

    [Theory]
    [MemberData(nameof(XamlFiles))]
    public void Theme_resources_are_consumed_dynamically(string file)
    {
        var xaml = Read(file);
        foreach (var key in ThemeKeys.All)
        {
            Assert.DoesNotContain($"{{StaticResource {key}}}", xaml, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(XamlFiles))]
    public void Views_never_hard_code_colors_or_font_names(string file)
    {
        if (Path.GetFileName(file) == "Theme.xaml")
        {
            return; // design-time defaults live here and are overwritten by ThemeService
        }

        var xaml = Read(file);
        Assert.DoesNotMatch(@"#[0-9A-Fa-f]{6}\b|#[0-9A-Fa-f]{8}\b", xaml);
        Assert.DoesNotMatch(@"FontFamily=""(?!\{DynamicResource)", xaml);
        Assert.DoesNotMatch(@"(Foreground|Background|BorderBrush|Fill|Stroke)=""(White|Black|Red|Green|Blue|Gray|Grey|Yellow|Orange|Lime|Cyan|Silver)""", xaml);
    }

    [Theory]
    [MemberData(nameof(XamlFiles))]
    public void No_update_badges_or_telemetry(string file)
    {
        var xaml = Read(file);
        foreach (var banned in new[] { "UPDATE AVAILABLE", "Update available", "CHECK FOR UPDATES", "Telemetry", "Analytics" })
        {
            Assert.DoesNotContain(banned, xaml, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData("src/LinuxCompatChecker.App/MainWindow.xaml")]
    [InlineData("src/LinuxCompatChecker.App/SettingsWindow.xaml")]
    public void Windows_use_the_terminal_window_style(string file)
    {
        Assert.Contains(@"Style=""{StaticResource TerminalWindowStyle}""", Read(file), StringComparison.Ordinal);
    }

    [Fact]
    public void Window_style_inherits_dynamic_accent_font_and_background()
    {
        var theme = Read("src/LinuxCompatChecker.App/Themes/Theme.xaml");
        var windowStyle = theme[theme.IndexOf(@"x:Key=""TerminalWindowStyle""", StringComparison.Ordinal)..];
        windowStyle = windowStyle[..windowStyle.IndexOf("</Style>", StringComparison.Ordinal)];

        Assert.Contains("{DynamicResource BackgroundBrush}", windowStyle, StringComparison.Ordinal);
        Assert.Contains("{DynamicResource AppFontFamily}", windowStyle, StringComparison.Ordinal);
        Assert.Contains("{DynamicResource AppFontSizeBase}", windowStyle, StringComparison.Ordinal);
    }

    [Fact]
    public void Theme_defines_design_time_defaults_for_every_key()
    {
        var theme = Read("src/LinuxCompatChecker.App/Themes/Theme.xaml");
        Assert.All(ThemeKeys.All, key => Assert.Contains($@"x:Key=""{key}""", theme, StringComparison.Ordinal));
    }

    [Fact]
    public void Main_window_shows_required_controls_and_labels()
    {
        var xaml = Read("src/LinuxCompatChecker.App/MainWindow.xaml");
        foreach (var expected in new[]
                 {
                     @"Content=""LOG""", @"Text=""Linux Compat Checker""", "[ SETTINGS ]", "FILTER BY NAME / PUBLISHER...",
                     @"Text=""APPLICATION""", @"Text=""STATUS""", @"Text=""SOURCE / EXPORT""", "SOURCE ↗", @"Text=""—""", "CLEAR",
                     "TerminalProgressBarStyle", "ProgressText", "IsProgressIndeterminate", "CtaButtonStyle",
                     @"Tag=""{Binding IsPrimaryActionEmphasized}""", "TableFrameStyle", "TableHeaderStyle", "TerminalListBoxStyle",
                 })
        {
            Assert.Contains(expected, xaml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Workspace_list_style_is_virtualized_with_flat_scrollbars()
    {
        var theme = Read("src/LinuxCompatChecker.App/Themes/Theme.xaml");
        var listStyle = theme[theme.IndexOf(@"x:Key=""TerminalListBoxStyle""", StringComparison.Ordinal)..];
        listStyle = listStyle[..listStyle.IndexOf("</Style>", StringComparison.Ordinal)];

        Assert.Contains(@"""VirtualizingPanel.IsVirtualizing"" Value=""True""", listStyle, StringComparison.Ordinal);
        Assert.Contains(@"""VirtualizingPanel.VirtualizationMode"" Value=""Recycling""", listStyle, StringComparison.Ordinal);
        Assert.Contains(@"<Style TargetType=""ScrollBar"">", theme, StringComparison.Ordinal);
        Assert.Contains(@"<Style TargetType=""CheckBox"">", theme, StringComparison.Ordinal);
    }

    [Fact]
    public void Settings_window_contains_only_the_allowed_controls()
    {
        var xaml = Read("src/LinuxCompatChecker.App/SettingsWindow.xaml");

        Assert.Contains("AccentOptions", xaml, StringComparison.Ordinal);
        Assert.Contains("FontOptions", xaml, StringComparison.Ordinal);
        Assert.Contains("OFFLINE MODE (LOCAL DB ONLY — SKIP PROTONDB &amp; ANTI-CHEAT)", xaml, StringComparison.Ordinal);
        Assert.Contains("AUTO-OPEN LOG DRAWER DURING SCAN", xaml, StringComparison.Ordinal);
        Assert.Contains(@"IsCancel=""True""", xaml, StringComparison.Ordinal);
        Assert.Equal(2, CheckBoxRegex().Matches(xaml).Count);
    }

    [Theory]
    [MemberData(nameof(XamlFiles))]
    public void Every_dynamic_resource_is_a_known_theme_key(string file)
    {
        var unknown = DynamicResourceRegex().Matches(Read(file))
            .Select(m => m.Groups[1].Value)
            .Where(key => !ThemeKeys.All.Contains(key))
            .Distinct()
            .ToList();

        Assert.Empty(unknown);
    }

    [Theory]
    [MemberData(nameof(XamlFiles))]
    public void Cold_neutral_brushes_are_not_used(string file)
    {
        Assert.DoesNotMatch(@"\{DynamicResource (SurfaceBrush|DividerBrush|TextMutedBrush)\}", Read(file));
    }

    [Fact]
    public void Table_and_log_are_framed_and_inset_to_the_same_width()
    {
        var xaml = Read("src/LinuxCompatChecker.App/MainWindow.xaml");

        Assert.Contains(@"Margin=""16,8,16,10"" Style=""{StaticResource TableFrameStyle}""", xaml, StringComparison.Ordinal);
        Assert.Contains(@"Margin=""16,0,16,10"" Style=""{StaticResource TableFrameStyle}""", xaml, StringComparison.Ordinal);
        Assert.Contains(@"Margin=""16,10,16,0""", xaml, StringComparison.Ordinal); // filter bar
        Assert.Contains(@"Margin=""16,0,16,14""", xaml, StringComparison.Ordinal); // status & action area
    }

    [Fact]
    public void Buttons_frames_and_badges_use_corner_radius_two()
    {
        var theme = Read("src/LinuxCompatChecker.App/Themes/Theme.xaml");
        foreach (var key in new[] { "TableFrameStyle", "StatusBadgeStyle" })
        {
            var style = theme[theme.IndexOf($@"x:Key=""{key}""", StringComparison.Ordinal)..];
            style = style[..style.IndexOf("</Style>", StringComparison.Ordinal)];
            Assert.Contains(@"""CornerRadius"" Value=""2""", style, StringComparison.Ordinal);
        }

        var button = theme[theme.IndexOf(@"<Style TargetType=""Button"">", StringComparison.Ordinal)..];
        button = button[..button.IndexOf("</Style>", StringComparison.Ordinal)];
        Assert.Contains(@"CornerRadius=""2""", button, StringComparison.Ordinal);
        Assert.Contains("{DynamicResource AccentBorderBrush}", button, StringComparison.Ordinal);
        Assert.Contains("{DynamicResource AccentSurfaceBrush}", button, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\{DynamicResource ([A-Za-z]+)\}")]
    private static partial Regex DynamicResourceRegex();

    [GeneratedRegex(@"CornerRadius=""([^""]+)""")]
    private static partial Regex CornerRadiusRegex();

    [GeneratedRegex(@"<CheckBox\b")]
    private static partial Regex CheckBoxRegex();
}
