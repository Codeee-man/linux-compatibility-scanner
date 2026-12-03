using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Theming;

namespace LinuxCompatChecker.Presentation.Theming;

/// <summary>A theme resource value, independent of any UI framework.</summary>
public abstract record ThemeResourceValue;

/// <summary>A solid color (becomes a frozen <c>SolidColorBrush</c>).</summary>
/// <param name="Hex">Color in <c>#RRGGBB</c> form.</param>
public sealed record ColorResource(string Hex) : ThemeResourceValue;

/// <summary>A font family.</summary>
/// <param name="UseBundledVt323">Load the embedded VT323 font first.</param>
/// <param name="FallbackStack">Comma-separated system font fallback stack.</param>
public sealed record FontResource(bool UseBundledVt323, string FallbackStack) : ThemeResourceValue;

/// <summary>A font size in device-independent pixels.</summary>
/// <param name="Value">Size.</param>
public sealed record SizeResource(double Value) : ThemeResourceValue;

/// <summary>
/// Computes every <see cref="ThemeKeys"/> value for given settings. The WPF ThemeService only converts these values
/// into brushes/fonts, so the full mapping is unit-testable without WPF.
/// </summary>
public static class ThemeResourcePlan
{
    /// <summary>Builds the resource map for <paramref name="settings"/>.</summary>
    public static IReadOnlyDictionary<string, ThemeResourceValue> Build(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var metrics = ThemePalette.GetFontMetrics(settings.FontPreset);
        var shades = ThemePalette.GetAccentShades(settings.AccentPreset);
        var appFont = new FontResource(settings.FontPreset == FontPreset.VT323, ThemePalette.GetFontFallbackStack(settings.FontPreset));
        var logFont = settings.FontPreset == FontPreset.Sans
            ? new FontResource(false, ThemePalette.GetFontFallbackStack(FontPreset.Mono))
            : appFont;

        return new Dictionary<string, ThemeResourceValue>(StringComparer.Ordinal)
        {
            [ThemeKeys.BackgroundBrush] = new ColorResource(ThemePalette.Background),
            [ThemeKeys.TextPrimaryBrush] = new ColorResource(ThemePalette.TextPrimary),

            [ThemeKeys.AccentBrush] = new ColorResource(ThemePalette.GetAccentHex(settings.AccentPreset)),
            [ThemeKeys.AccentForegroundBrush] = new ColorResource(ThemePalette.AccentForeground),
            [ThemeKeys.AccentDimBrush] = new ColorResource(shades.Dim),
            [ThemeKeys.AccentBorderBrush] = new ColorResource(shades.Border),
            [ThemeKeys.AccentDividerBrush] = new ColorResource(shades.Divider),
            [ThemeKeys.AccentSurfaceBrush] = new ColorResource(shades.Surface),

            [ThemeKeys.StatusFullBrush] = new ColorResource(ThemePalette.GetStatusHex(CompatibilityStatus.Full)),
            [ThemeKeys.StatusPartialBrush] = new ColorResource(ThemePalette.GetStatusHex(CompatibilityStatus.Partial)),
            [ThemeKeys.StatusBadBrush] = new ColorResource(ThemePalette.GetStatusHex(CompatibilityStatus.Bad)),
            [ThemeKeys.StatusNoneBrush] = new ColorResource(ThemePalette.GetStatusHex(CompatibilityStatus.None)),
            [ThemeKeys.StatusUnknownBrush] = new ColorResource(ThemePalette.GetStatusHex(CompatibilityStatus.Unknown)),

            [ThemeKeys.LogInfoBrush] = new ColorResource(ThemePalette.GetLogCategoryHex(ScanLogCategory.Info)),
            [ThemeKeys.LogSuccessBrush] = new ColorResource(ThemePalette.GetLogCategoryHex(ScanLogCategory.Success)),
            [ThemeKeys.LogWarningBrush] = new ColorResource(ThemePalette.GetLogCategoryHex(ScanLogCategory.Warning)),
            [ThemeKeys.LogErrorBrush] = new ColorResource(ThemePalette.GetLogCategoryHex(ScanLogCategory.Error)),

            [ThemeKeys.FontFamily] = appFont,
            [ThemeKeys.LogFontFamily] = logFont,
            [ThemeKeys.FontSizeBase] = new SizeResource(metrics.Base),
            [ThemeKeys.FontSizeSmall] = new SizeResource(metrics.Small),
            [ThemeKeys.FontSizeTitle] = new SizeResource(metrics.Title),
        };
    }
}
