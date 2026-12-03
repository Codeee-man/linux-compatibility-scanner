using System.Text.Json.Serialization;
using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Export;

namespace LinuxCompatChecker.Core.Models;

/// <summary>
/// Sanitized export DTO for an installed application that is not yet in the compatibility databases.
/// <para>
/// Its JSON shape mirrors <see cref="AppDatabaseEntry"/> / <c>data/apps-db.schema.json</c>, so an exported
/// snippet can be pasted straight into <c>data/apps-db.json</c> for a community pull request once the
/// contributor fills in <see cref="Status"/>, <see cref="Notes"/> and <see cref="SourceUrl"/>.
/// </para>
/// <para>
/// Privacy: this type intentionally has no install location, uninstall string, registry key, user name,
/// machine name, SID or hardware identifier. Instances should be built through
/// <see cref="TryCreate(string, string?, IEnumerable{string}?, ExportSanitizer?)"/>, which runs every
/// text field through <see cref="ExportSanitizer"/>.
/// </para>
/// </summary>
public sealed record UnknownAppExportEntry
{
    /// <summary>Suggested kebab-case identifier derived from the sanitized name.</summary>
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    /// <summary>Sanitized application display name.</summary>
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>Sanitized alias list; always starts with the observed (sanitized) display name.</summary>
    [JsonPropertyName("aliases")]
    public required IReadOnlyList<string> Aliases { get; init; }

    /// <summary>Sanitized publisher, or an empty string when unknown.</summary>
    [JsonPropertyName("publisher")]
    public string Publisher { get; init; } = string.Empty;

    /// <summary>Always <see cref="CompatibilityStatus.Unknown"/> on export; the contributor sets the real tier.</summary>
    [JsonPropertyName("status")]
    public CompatibilityStatus Status { get; init; } = CompatibilityStatus.Unknown;

    /// <summary>Empty placeholder for the contributor's notes.</summary>
    [JsonPropertyName("notes")]
    public string Notes { get; init; } = string.Empty;

    /// <summary>Empty placeholder for the contributor's public source URL.</summary>
    [JsonPropertyName("sourceUrl")]
    public string SourceUrl { get; init; } = string.Empty;

    /// <summary>
    /// Builds a sanitized export entry from raw installed-program metadata.
    /// </summary>
    /// <param name="displayName">Raw display name as reported by Windows.</param>
    /// <param name="publisher">Raw publisher, if any.</param>
    /// <param name="aliases">Additional raw names, if any.</param>
    /// <param name="sanitizer">Sanitizer to use; defaults to <see cref="ExportSanitizer.ForCurrentEnvironment"/>.</param>
    /// <returns>The sanitized entry, or <see langword="null"/> if nothing usable remains after sanitization.</returns>
    public static UnknownAppExportEntry? TryCreate(
        string displayName,
        string? publisher = null,
        IEnumerable<string>? aliases = null,
        ExportSanitizer? sanitizer = null)
    {
        sanitizer ??= ExportSanitizer.ForCurrentEnvironment();

        var observed = sanitizer.SanitizeText(displayName);
        if (observed.Length == 0)
        {
            return null;
        }

        // Clean product name without version / architecture noise; the observed name stays as the first alias
        // so the entry matches the exact Windows display name.
        var name = NameNormalizer.Clean(observed);
        if (name.Length == 0)
        {
            name = observed;
        }

        var aliasList = new List<string> { observed };
        foreach (var raw in aliases ?? [])
        {
            var alias = sanitizer.SanitizeText(raw);
            if (alias.Length > 0 && !aliasList.Contains(alias, StringComparer.OrdinalIgnoreCase))
            {
                aliasList.Add(alias);
            }
        }

        return new UnknownAppExportEntry
        {
            Id = IdGenerator.ToKebabCaseId(name),
            Name = name,
            Aliases = aliasList,
            Publisher = sanitizer.SanitizeText(publisher),
        };
    }
}
