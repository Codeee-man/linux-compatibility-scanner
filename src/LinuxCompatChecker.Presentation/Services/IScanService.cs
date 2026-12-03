using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Diagnostics;

namespace LinuxCompatChecker.Presentation.Services;

/// <summary>Runs read-only scans. Implemented by the App's composition root; faked in tests.</summary>
public interface IScanService
{
    /// <summary>Log sink receiving scan events for the LOG drawer.</summary>
    ScanLog Log { get; }

    /// <summary>Scans installed apps/games and resolves their compatibility.</summary>
    Task<IReadOnlyList<CompatibilityResult>> ScanAsync(ScanOptions options, IProgress<ScanProgress>? progress, CancellationToken cancellationToken);
}
