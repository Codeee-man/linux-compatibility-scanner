using System.Text.Json.Serialization;

namespace LinuxCompatChecker.Core.Models;

/// <summary>
/// Linux compatibility tier of a Windows application or game.
/// Serialized as its exact member name (e.g. <c>"Full"</c>) in <c>data/apps-db.json</c> and in exports.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<CompatibilityStatus>))]
public enum CompatibilityStatus
{
    /// <summary>
    /// Not yet present in the compatibility databases.
    /// Only used for scan results and exports; never valid inside the curated <c>data/apps-db.json</c>.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// Runs smoothly on Linux with performance equal to or better than Windows.
    /// </summary>
    Full = 1,

    /// <summary>
    /// Performance is lower than on Windows or minor workarounds are needed,
    /// but the application runs within acceptable limits.
    /// </summary>
    Partial = 2,

    /// <summary>
    /// Significantly degraded performance, or major issues / broken functionality.
    /// </summary>
    Bad = 3,

    /// <summary>
    /// Does not work on Linux.
    /// </summary>
    None = 4,
}
