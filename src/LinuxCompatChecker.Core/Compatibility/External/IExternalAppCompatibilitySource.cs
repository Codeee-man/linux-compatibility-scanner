using LinuxCompatChecker.Core.Scanning;

namespace LinuxCompatChecker.Core.Compatibility.External;

/// <summary>
/// An official bulk catalog consulted FIRST for desktop applications (before the community database).
/// <para>
/// Privacy: implementations must never send installed application names. They download a public catalog once per
/// scan (<see cref="LoadCatalogAsync"/>) and match locally in memory.
/// </para>
/// </summary>
public interface IExternalAppCompatibilitySource
{
    /// <summary>Source name for logs, e.g. <c>Flathub (Verified)</c>.</summary>
    string Name { get; }

    /// <summary>
    /// Downloads and indexes the catalog for one scan. Returns an unavailable catalog instead of throwing when offline;
    /// only caller cancellation is propagated.
    /// </summary>
    Task<IExternalAppCatalog> LoadCatalogAsync(CancellationToken cancellationToken);
}

/// <summary>An in-memory catalog for one scan session.</summary>
public interface IExternalAppCatalog
{
    /// <summary>Source name, e.g. <c>Flathub (Verified)</c>.</summary>
    string SourceName { get; }

    /// <summary><see langword="false"/> when the catalog could not be downloaded or parsed.</summary>
    bool IsAvailable { get; }

    /// <summary>Short reason when <see cref="IsAvailable"/> is <see langword="false"/>.</summary>
    string? UnavailableReason { get; }

    /// <summary>Number of indexed entries.</summary>
    int EntryCount { get; }

    /// <summary>Resolves a desktop application, or returns <see langword="null"/> when there is no safe match.</summary>
    CompatibilityResult? TryResolve(ScannedApp app);
}
