using System.Text.Json.Serialization;

namespace LinuxCompatChecker.Core.Models;

/// <summary>
/// One curated entry of the community database <c>data/apps-db.json</c>.
/// Shape is defined by <c>data/apps-db.schema.json</c>.
/// </summary>
public sealed record AppDatabaseEntry
{
    /// <summary>Unique, stable kebab-case identifier (e.g. <c>visual-studio-code</c>).</summary>
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    /// <summary>Human-readable application name.</summary>
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>
    /// Names under which the application appears in Windows installed-program lists.
    /// Used for matching scan results; must contain at least one entry.
    /// </summary>
    [JsonPropertyName("aliases")]
    public required IReadOnlyList<string> Aliases { get; init; }

    /// <summary>Optional publisher / vendor name.</summary>
    [JsonPropertyName("publisher")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Publisher { get; init; }

    /// <summary>Compatibility tier. Curated entries must be Full, Partial, Bad or None.</summary>
    [JsonPropertyName("status")]
    public required CompatibilityStatus Status { get; init; }

    /// <summary>Optional free-text notes (workarounds, native build availability, caveats).</summary>
    [JsonPropertyName("notes")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Notes { get; init; }

    /// <summary>Optional public URL backing the rating.</summary>
    [JsonPropertyName("sourceUrl")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SourceUrl { get; init; }
}
