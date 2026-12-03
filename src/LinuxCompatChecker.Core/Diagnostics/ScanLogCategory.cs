namespace LinuxCompatChecker.Core.Diagnostics;

/// <summary>Color-coded category of a <see cref="ScanLogEvent"/>.</summary>
public enum ScanLogCategory
{
    /// <summary>Neutral progress information.</summary>
    Info = 0,

    /// <summary>A step completed successfully.</summary>
    Success = 1,

    /// <summary>Degraded but recoverable condition (offline source, skipped file).</summary>
    Warning = 2,

    /// <summary>A component failed; the scan continues with the remaining components.</summary>
    Error = 3,
}
