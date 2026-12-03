namespace LinuxCompatChecker.Core.Models;

/// <summary>User-selectable UI typography presets. Font stacks live in <see cref="Theming.ThemePalette"/>.</summary>
public enum FontPreset
{
    /// <summary>Bundled VT323 pixel terminal font (default, slightly enlarged for legibility).</summary>
    VT323 = 0,

    /// <summary>Monospace: Consolas / JetBrains Mono / system monospace.</summary>
    Mono = 1,

    /// <summary>Sans-serif: Segoe UI.</summary>
    Sans = 2,
}
