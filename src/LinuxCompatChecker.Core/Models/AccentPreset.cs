namespace LinuxCompatChecker.Core.Models;

/// <summary>User-selectable UI accent color presets. Hex values live in <see cref="Theming.ThemePalette"/>.</summary>
public enum AccentPreset
{
    /// <summary>Matrix Green, <c>#00FF66</c> (default).</summary>
    MatrixGreen = 0,

    /// <summary>Vivid Orange, <c>#FF6B1A</c>.</summary>
    VividOrange = 1,

    /// <summary>Cyan, <c>#00E5FF</c>.</summary>
    Cyan = 2,

    /// <summary>Amber, <c>#FFB000</c>.</summary>
    Amber = 3,

    /// <summary>Silver, <c>#E4E8EF</c>.</summary>
    Silver = 4,
}
