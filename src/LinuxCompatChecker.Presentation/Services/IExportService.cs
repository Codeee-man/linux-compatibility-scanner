using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Export;

namespace LinuxCompatChecker.Presentation.Services;

/// <summary>Writes the sanitized Unknown-app export.</summary>
public interface IExportService
{
    /// <summary>Exports the Unknown items of <paramref name="items"/> to <paramref name="filePath"/>; returns the entry count.</summary>
    Task<int> ExportAsync(string filePath, IReadOnlyList<CompatibilityResult> items, CancellationToken cancellationToken);
}

/// <summary>Default export: <see cref="UnknownAppExporter.ExportToFileAsync"/> with the current-environment sanitizer.</summary>
public sealed class UnknownAppExportService : IExportService
{
    /// <inheritdoc />
    public Task<int> ExportAsync(string filePath, IReadOnlyList<CompatibilityResult> items, CancellationToken cancellationToken) =>
        UnknownAppExporter.ExportToFileAsync(filePath, items, cancellationToken);
}
