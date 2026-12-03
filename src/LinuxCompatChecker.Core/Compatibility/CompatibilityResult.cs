using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Scanning;

namespace LinuxCompatChecker.Core.Compatibility;

/// <summary>Linux compatibility verdict for one scanned application or game.</summary>
public sealed record CompatibilityResult
{
    /// <summary>The scanned item.</summary>
    public required ScannedApp App { get; init; }

    /// <summary>Compatibility tier.</summary>
    public required CompatibilityStatus Status { get; init; }

    /// <summary>Concise reason / notes (e.g. <c>ProtonDB: Gold</c>).</summary>
    public string Notes { get; init; } = string.Empty;

    /// <summary>Name of the source that produced the verdict (e.g. <c>ProtonDB</c>).</summary>
    public string SourceName { get; init; } = string.Empty;

    /// <summary>Public URL backing the verdict, if any.</summary>
    public string? SourceUrl { get; init; }

    /// <summary>Anti-cheat information, when the game is listed on AreWeAntiCheatYet.</summary>
    public AntiCheatInfo? AntiCheat { get; init; }

    /// <summary>Id of the matched <c>apps-db.json</c> entry, when resolved from the community database.</summary>
    public string? MatchedEntryId { get; init; }
}
