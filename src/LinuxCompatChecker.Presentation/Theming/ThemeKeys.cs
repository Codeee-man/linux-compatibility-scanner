namespace LinuxCompatChecker.Presentation.Theming;

/// <summary>
/// Resource keys published by the App's ThemeService. XAML must consume them with <c>{DynamicResource ...}</c>
/// (never StaticResource) so accent/font changes redraw instantly.
/// </summary>
public static class ThemeKeys
{
    // Base palette (accent-independent)
    public const string BackgroundBrush = "BackgroundBrush";

    /// <summary>Light text for long-form content (LOG messages, tooltips).</summary>
    public const string TextPrimaryBrush = "TextPrimaryBrush";

    // User accent and its derived, accent-tinted structural shades (recomputed for every preset)
    public const string AccentBrush = "AccentBrush";

    /// <summary>Dark inverse text drawn on solid accent surfaces (primary CTA).</summary>
    public const string AccentForegroundBrush = "AccentForegroundBrush";

    /// <summary>Secondary text: metadata sublines, column headers, inactive labels.</summary>
    public const string AccentDimBrush = "AccentDimBrush";

    /// <summary>1px frames: outer table frame, top-bar buttons, inputs, progress track.</summary>
    public const string AccentBorderBrush = "AccentBorderBrush";

    /// <summary>Subtle 1px row separators inside the table.</summary>
    public const string AccentDividerBrush = "AccentDividerBrush";

    /// <summary>Tinted dark surface: buttons, header row, row hover, secondary CTA.</summary>
    public const string AccentSurfaceBrush = "AccentSurfaceBrush";

    // Semantic status colors (independent of accent)
    public const string StatusFullBrush = "StatusFullBrush";
    public const string StatusPartialBrush = "StatusPartialBrush";
    public const string StatusBadBrush = "StatusBadBrush";
    public const string StatusNoneBrush = "StatusNoneBrush";
    public const string StatusUnknownBrush = "StatusUnknownBrush";

    // LOG drawer category colors (independent of accent)
    public const string LogInfoBrush = "LogInfoBrush";
    public const string LogSuccessBrush = "LogSuccessBrush";
    public const string LogWarningBrush = "LogWarningBrush";
    public const string LogErrorBrush = "LogErrorBrush";

    // Typography
    public const string FontFamily = "AppFontFamily";

    /// <summary>Monospace family for the LOG drawer (the app font, or a monospace stack when the Sans preset is active).</summary>
    public const string LogFontFamily = "LogFontFamily";
    public const string FontSizeBase = "AppFontSizeBase";
    public const string FontSizeSmall = "AppFontSizeSmall";
    public const string FontSizeTitle = "AppFontSizeTitle";

    /// <summary>Every key, for completeness checks.</summary>
    public static IReadOnlyList<string> All { get; } = typeof(ThemeKeys)
        .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (string)f.GetRawConstantValue()!)
        .ToList();
}
