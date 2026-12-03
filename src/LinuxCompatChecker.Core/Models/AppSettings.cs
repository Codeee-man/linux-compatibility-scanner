using System.Text.Json.Serialization;

namespace LinuxCompatChecker.Core.Models;

/// <summary>
/// Local user UI preferences, persisted as JSON on the user's machine only.
/// Must never contain paths, user names or any other personal data.
/// </summary>
public sealed record AppSettings
{
    /// <summary>Current settings file format version.</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>Settings file format version, for forward-compatible migrations.</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>Active accent color preset. Defaults to <see cref="AccentPreset.MatrixGreen"/>.</summary>
    [JsonPropertyName("accentPreset")]
    public AccentPreset AccentPreset { get; init; } = AccentPreset.MatrixGreen;

    /// <summary>Active typography preset. Defaults to <see cref="FontPreset.VT323"/>.</summary>
    [JsonPropertyName("fontPreset")]
    public FontPreset FontPreset { get; init; } = FontPreset.VT323;

    /// <summary>
    /// When <see langword="true"/>, scans use the local community database only and skip ProtonDB and
    /// AreWeAntiCheatYet lookups (no network requests). Defaults to <see langword="false"/>.
    /// </summary>
    [JsonPropertyName("offlineMode")]
    public bool OfflineMode { get; init; }

    /// <summary>Opens the LOG drawer automatically when a scan starts. Defaults to <see langword="false"/>.</summary>
    [JsonPropertyName("autoOpenLogOnScan")]
    public bool AutoOpenLogOnScan { get; init; }

    /// <summary>Factory defaults.</summary>
    public static AppSettings Default { get; } = new();

    /// <summary>True when every enum value is a defined member (guards against hand-edited files).</summary>
    [JsonIgnore]
    public bool IsValid => Enum.IsDefined(AccentPreset) && Enum.IsDefined(FontPreset);
}
