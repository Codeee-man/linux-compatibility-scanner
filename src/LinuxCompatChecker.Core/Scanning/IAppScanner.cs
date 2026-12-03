namespace LinuxCompatChecker.Core.Scanning;

/// <summary>A strictly read-only source of installed applications or games.</summary>
public interface IAppScanner
{
    /// <summary>Human-readable scanner name for progress and log output.</summary>
    string Name { get; }

    /// <summary>Enumerates installed items. Must never modify the system.</summary>
    Task<IReadOnlyList<ScannedApp>> ScanAsync(CancellationToken cancellationToken);
}
