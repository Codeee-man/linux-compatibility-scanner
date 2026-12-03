namespace LinuxCompatChecker.Presentation.ViewModels;

/// <summary>Lifecycle of the main workspace.</summary>
public enum ScanState
{
    /// <summary>No scan has run yet.</summary>
    Idle = 0,

    /// <summary>A scan is in progress.</summary>
    Scanning = 1,

    /// <summary>The last scan finished and results are shown.</summary>
    Completed = 2,

    /// <summary>The last scan was cancelled by the user.</summary>
    Cancelled = 3,

    /// <summary>The last scan failed.</summary>
    Failed = 4,
}

/// <summary>Item type filter.</summary>
public enum ItemTypeFilter
{
    /// <summary>Applications and games.</summary>
    All = 0,

    /// <summary>Applications only.</summary>
    Apps = 1,

    /// <summary>Games only.</summary>
    Games = 2,
}
