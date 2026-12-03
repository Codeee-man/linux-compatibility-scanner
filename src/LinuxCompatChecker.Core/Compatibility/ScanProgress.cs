namespace LinuxCompatChecker.Core.Compatibility;

/// <summary>Phase of a scan.</summary>
public enum ScanPhase
{
    /// <summary>Running installed-program scanners.</summary>
    Scanning = 0,

    /// <summary>Merging duplicates across scanners.</summary>
    Deduplicating = 1,

    /// <summary>Downloading the AreWeAntiCheatYet dataset.</summary>
    LoadingAntiCheatData = 2,

    /// <summary>Downloading official bulk app catalogs (e.g. the Flathub AppStream catalog).</summary>
    LoadingCatalogs = 3,

    /// <summary>Resolving compatibility for each item.</summary>
    Resolving = 4,

    /// <summary>Scan finished.</summary>
    Completed = 5,
}

/// <summary>Structured progress snapshot for the status bar.</summary>
/// <param name="Phase">Current phase.</param>
/// <param name="Completed">Items completed in this phase.</param>
/// <param name="Total">Total items in this phase.</param>
/// <param name="Message">Short status message.</param>
public sealed record ScanProgress(ScanPhase Phase, int Completed, int Total, string Message)
{
    /// <summary>Completion ratio in [0, 1] for this phase.</summary>
    public double Fraction => Total <= 0 ? (Phase == ScanPhase.Completed ? 1 : 0) : Math.Clamp((double)Completed / Total, 0, 1);
}
