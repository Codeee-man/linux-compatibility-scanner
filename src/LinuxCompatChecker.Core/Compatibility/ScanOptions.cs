namespace LinuxCompatChecker.Core.Compatibility;

/// <summary>Per-scan options chosen by the user.</summary>
public sealed record ScanOptions
{
    /// <summary>Default options: online lookups enabled.</summary>
    public static ScanOptions Default { get; } = new();

    /// <summary>
    /// When <see langword="true"/>, only the local community database is used: no ProtonDB or AreWeAntiCheatYet
    /// requests are made.
    /// </summary>
    public bool OfflineMode { get; init; }
}
