using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.Models;

namespace LinuxCompatChecker.Core.Theming;

/// <summary>
/// UI-framework-independent source of truth for the Flat Dark Terminal design system colors and fonts.
/// The WPF <c>ThemeService</c> converts these values into brushes and font families.
/// </summary>
public static class ThemePalette
{
    /// <summary>Window / page background (deep near-black).</summary>
    public const string Background = "#080A08";

    /// <summary>Light body text for long-form content (LOG messages, tooltips).</summary>
    public const string TextPrimary = "#D6DCD6";

    /// <summary>Dark inverse text drawn on solid accent surfaces (primary CTA, pressed buttons).</summary>
    public const string AccentForeground = "#060806";

    /// <summary>How much of the (slightly desaturated) accent is mixed into <see cref="Background"/> per tinted token.</summary>
    public const double SurfaceTint = 0.08;

    /// <summary>Mix ratio for <see cref="AccentShades.Divider"/>.</summary>
    public const double DividerTint = 0.15;

    /// <summary>Mix ratio for <see cref="AccentShades.Border"/>.</summary>
    public const double BorderTint = 0.26;

    /// <summary>Mix ratio for <see cref="AccentShades.Dim"/>.</summary>
    public const double DimTint = 0.60;

    /// <summary>How far the accent is pulled toward mid-gray before tinting, so dark shades stay calm.</summary>
    public const double TintDesaturation = 0.25;

    /// <summary>
    /// Accent-tinted structural colors for a preset (Driver Installer–style monochrome chrome). Each shade is the
    /// accent desaturated by <see cref="TintDesaturation"/> and mixed into <see cref="Background"/>, so all five
    /// presets get cohesive dark surfaces, dividers, borders and dim text without any neutral gray.
    /// </summary>
    public static AccentShades GetAccentShades(AccentPreset preset)
    {
        var accent = Desaturate(GetAccentHex(preset), TintDesaturation);
        return new AccentShades(
            Surface: Mix(Background, accent, SurfaceTint),
            Divider: Mix(Background, accent, DividerTint),
            Border: Mix(Background, accent, BorderTint),
            Dim: Mix(Background, accent, DimTint));
    }

    /// <summary>Linear RGB mix: <paramref name="amount"/> 0 returns <paramref name="from"/>, 1 returns <paramref name="to"/>.</summary>
    public static string Mix(string from, string to, double amount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(amount, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(amount, 1);
        var a = ParseHex(from);
        var b = ParseHex(to);
        return ToHex(
            Lerp(a.R, b.R, amount),
            Lerp(a.G, b.G, amount),
            Lerp(a.B, b.B, amount));
    }

    /// <summary>Pulls a color toward mid-gray (<c>#808080</c>) by <paramref name="amount"/>.</summary>
    public static string Desaturate(string hex, double amount) => Mix(hex, "#808080", amount);

    /// <summary>Relative luminance (0–1, sRGB) used by tests to check token ordering and contrast.</summary>
    public static double GetRelativeLuminance(string hex)
    {
        var (r, g, b) = ParseHex(hex);
        static double Channel(byte c)
        {
            var v = c / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(r)) + (0.7152 * Channel(g)) + (0.0722 * Channel(b));
    }

    private static byte Lerp(byte a, byte b, double t) => (byte)Math.Round(a + ((b - a) * t), MidpointRounding.AwayFromZero);

    private static (byte R, byte G, byte B) ParseHex(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        if (hex.Length != 7 || hex[0] != '#')
        {
            throw new FormatException($"Expected #RRGGBB, got '{hex}'.");
        }

        var value = Convert.ToInt32(hex[1..], 16);
        return ((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    private static string ToHex(byte r, byte g, byte b) => $"#{r:X2}{g:X2}{b:X2}";

    /// <summary>All accent presets in display order.</summary>
    public static IReadOnlyList<AccentPreset> AccentPresets { get; } = Enum.GetValues<AccentPreset>();

    /// <summary>All font presets in display order.</summary>
    public static IReadOnlyList<FontPreset> FontPresets { get; } = Enum.GetValues<FontPreset>();

    /// <summary>LOG drawer color of a log category (independent of the selected accent).</summary>
    public static string GetLogCategoryHex(ScanLogCategory category) => category switch
    {
        ScanLogCategory.Info => "#78808A",
        ScanLogCategory.Success => "#00FF66",
        ScanLogCategory.Warning => "#FFB000",
        ScanLogCategory.Error => "#FF4444",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "Unknown log category."),
    };

    /// <summary>Hex color of an accent preset.</summary>
    public static string GetAccentHex(AccentPreset preset) => preset switch
    {
        AccentPreset.MatrixGreen => "#00FF66",
        AccentPreset.VividOrange => "#FF6B1A",
        AccentPreset.Cyan => "#00E5FF",
        AccentPreset.Amber => "#FFB000",
        AccentPreset.Silver => "#E4E8EF",
        _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown accent preset."),
    };

    /// <summary>Human-readable accent preset name, e.g. <c>Matrix Green</c>.</summary>
    public static string GetDisplayName(AccentPreset preset) => preset switch
    {
        AccentPreset.MatrixGreen => "Matrix Green",
        AccentPreset.VividOrange => "Vivid Orange",
        AccentPreset.Cyan => "Cyan",
        AccentPreset.Amber => "Amber",
        AccentPreset.Silver => "Silver",
        _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown accent preset."),
    };

    /// <summary>Semantic status color; independent of the selected accent.</summary>
    public static string GetStatusHex(CompatibilityStatus status) => status switch
    {
        CompatibilityStatus.Full => "#00FF66",
        CompatibilityStatus.Partial => "#FFB000",
        CompatibilityStatus.Bad => "#FF6B1A",
        CompatibilityStatus.None => "#FF4444",
        CompatibilityStatus.Unknown => "#555E55",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown compatibility status."),
    };

    /// <summary>UPPERCASE badge label for a status, e.g. <c>PARTIAL</c>.</summary>
    public static string GetStatusLabel(CompatibilityStatus status) => status.ToString().ToUpperInvariant();

    /// <summary>Human-readable font preset name.</summary>
    public static string GetDisplayName(FontPreset preset) => preset switch
    {
        FontPreset.VT323 => "VT323",
        FontPreset.Mono => "Mono",
        FontPreset.Sans => "Sans",
        _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown font preset."),
    };

    /// <summary>
    /// Comma-separated system font fallback stack for a preset. For <see cref="FontPreset.VT323"/> the bundled
    /// font is resolved first by the UI layer; this stack is only the fallback.
    /// </summary>
    public static string GetFontFallbackStack(FontPreset preset) => preset switch
    {
        FontPreset.VT323 => "Consolas, Courier New",
        FontPreset.Mono => "Consolas, JetBrains Mono, Cascadia Mono, Courier New",
        FontPreset.Sans => "Segoe UI, Arial",
        _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown font preset."),
    };

    /// <summary>
    /// Font sizes (device-independent pixels) for a preset. VT323 is a small-x-height pixel font,
    /// so it is slightly enlarged for clear legibility.
    /// </summary>
    public static FontMetrics GetFontMetrics(FontPreset preset) => preset switch
    {
        FontPreset.VT323 => new FontMetrics(Base: 20, Small: 17, Title: 32),
        FontPreset.Mono => new FontMetrics(Base: 14, Small: 12, Title: 22),
        FontPreset.Sans => new FontMetrics(Base: 14, Small: 12, Title: 22),
        _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown font preset."),
    };
}

/// <summary>Font sizes for one typography preset.</summary>
/// <param name="Base">Body text size.</param>
/// <param name="Small">Metadata sublines, badges and status bar.</param>
/// <param name="Title">Centered application title.</param>
public readonly record struct FontMetrics(double Base, double Small, double Title);

/// <summary>Accent-tinted structural colors derived from one accent preset.</summary>
/// <param name="Surface">Tinted dark surface (buttons, header row, hover, disabled CTA).</param>
/// <param name="Divider">Subtle 1px row separators inside the table.</param>
/// <param name="Border">1px frames: outer table frame, top-bar buttons, inputs, progress track.</param>
/// <param name="Dim">Secondary text: metadata sublines, column headers, inactive labels.</param>
public readonly record struct AccentShades(string Surface, string Divider, string Border, string Dim);
