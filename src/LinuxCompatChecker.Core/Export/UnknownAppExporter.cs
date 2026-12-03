using System.Text;
using System.Text.Json;
using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Data;
using LinuxCompatChecker.Core.Models;

namespace LinuxCompatChecker.Core.Export;

/// <summary>
/// Produces sanitized <c>apps-db.json</c>-shaped snippets for user-selected <see cref="CompatibilityStatus.Unknown"/>
/// items, ready to be completed and pasted into <c>data/apps-db.json</c> for a community pull request.
/// <para>
/// Zero-PII: every text field passes through <see cref="ExportSanitizer"/>; the export DTO has no path or identity
/// fields. Entries that resolve to the same id are merged (aliases combined), so ids are unique per batch.
/// </para>
/// </summary>
public static class UnknownAppExporter
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Exports the <see cref="CompatibilityStatus.Unknown"/> items of <paramref name="items"/> (other statuses are
    /// ignored) as a pretty-printed JSON array.
    /// </summary>
    /// <param name="items">Scan results selected by the user.</param>
    /// <param name="sanitizer">Sanitizer; defaults to <see cref="ExportSanitizer.ForCurrentEnvironment"/>.</param>
    public static string ExportToJson(IEnumerable<CompatibilityResult> items, ExportSanitizer? sanitizer = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        return ToJson(CreateEntries(items, sanitizer ?? ExportSanitizer.ForCurrentEnvironment()));
    }

    /// <summary>Writes <see cref="ExportToJson"/> output to a user-chosen file (UTF-8, no BOM).</summary>
    /// <param name="filePath">Destination chosen by the user. The path itself is never written into the file.</param>
    /// <param name="items">Scan results selected by the user.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="sanitizer">Sanitizer; defaults to <see cref="ExportSanitizer.ForCurrentEnvironment"/>.</param>
    /// <returns>The number of exported entries.</returns>
    public static async Task<int> ExportToFileAsync(
        string filePath,
        IEnumerable<CompatibilityResult> items,
        CancellationToken cancellationToken,
        ExportSanitizer? sanitizer = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(items);

        var entries = Merge(CreateEntries(items, sanitizer ?? ExportSanitizer.ForCurrentEnvironment()));
        var json = JsonSerializer.Serialize(entries, CompatJson.Options) + "\n";
        await File.WriteAllTextAsync(filePath, json, Utf8NoBom, cancellationToken).ConfigureAwait(false);
        return entries.Count;
    }

    /// <summary>
    /// Serializes entries as an indented JSON array, merging entries with the same id and sorting by id.
    /// </summary>
    public static string ToJson(IEnumerable<UnknownAppExportEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return JsonSerializer.Serialize(Merge(entries), CompatJson.Options);
    }

    private static IEnumerable<UnknownAppExportEntry> CreateEntries(IEnumerable<CompatibilityResult> items, ExportSanitizer sanitizer) =>
        items
            .Where(r => r is not null && r.Status == CompatibilityStatus.Unknown)
            .Select(r => UnknownAppExportEntry.TryCreate(r.App.DisplayName, r.App.Publisher, sanitizer: sanitizer))
            .OfType<UnknownAppExportEntry>();

    private static List<UnknownAppExportEntry> Merge(IEnumerable<UnknownAppExportEntry> entries) =>
        entries
            .GroupBy(e => e.Id, StringComparer.Ordinal)
            .Select(group =>
            {
                var first = group.First();
                var aliases = group
                    .SelectMany(e => e.Aliases)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var publisher = group.Select(e => e.Publisher).FirstOrDefault(p => p.Length > 0) ?? string.Empty;
                return first with { Aliases = aliases, Publisher = publisher };
            })
            .OrderBy(e => e.Id, StringComparer.Ordinal)
            .ToList();
}
