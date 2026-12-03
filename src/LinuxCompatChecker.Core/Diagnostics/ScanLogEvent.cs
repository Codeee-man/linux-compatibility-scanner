using System.Globalization;

namespace LinuxCompatChecker.Core.Diagnostics;

/// <summary>
/// One structured log line for the LOG drawer. Local display only: never transmitted, and messages never
/// contain file paths or user/machine identifiers.
/// </summary>
/// <param name="Timestamp">Local time the event was recorded.</param>
/// <param name="Category">Severity / color category.</param>
/// <param name="Message">Human-readable message.</param>
public sealed record ScanLogEvent(DateTimeOffset Timestamp, ScanLogCategory Category, string Message)
{
    /// <summary>Local wall-clock time as <c>HH:mm:ss</c>.</summary>
    public string TimeText => Timestamp.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>UPPERCASE category label, e.g. <c>WARNING</c>.</summary>
    public string CategoryText => Category.ToString().ToUpperInvariant();
}
