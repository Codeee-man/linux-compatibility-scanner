using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using LinuxCompatChecker.Core.Export;

namespace LinuxCompatChecker.Core.Diagnostics;

/// <summary>
/// Builds the local, zero-PII crash summary written to <c>%LOCALAPPDATA%\LinuxCompatChecker\crash.log</c>.
/// It contains exception type names, sanitized messages and stack frames (method names only — source file paths are
/// removed), the app version and the OS version. Paths, Windows user names, machine and domain names, SIDs, GUIDs and
/// e-mail addresses are stripped with <see cref="ExportSanitizer"/>. The file never leaves the machine.
/// </summary>
public static partial class CrashReportFormatter
{
    /// <summary>Maximum number of stack frames kept per exception.</summary>
    public const int MaxFrames = 40;

    /// <summary>Maximum depth of inner exceptions included.</summary>
    public const int MaxInnerExceptions = 8;

    private const string EmptyArgumentsPlaceholder = "LccEmptyArguments7f3a";

    /// <summary>Formats a crash report.</summary>
    /// <param name="exception">The unhandled exception.</param>
    /// <param name="source">Where it was caught, e.g. <c>Dispatcher</c>, <c>AppDomain</c>, <c>TaskScheduler</c>.</param>
    /// <param name="timestamp">Local time of the crash.</param>
    /// <param name="appVersion">Application version.</param>
    /// <param name="sanitizer">Sanitizer; defaults to <see cref="ExportSanitizer.ForCurrentEnvironment"/>.</param>
    public static string Format(Exception exception, string source, DateTimeOffset timestamp, string appVersion, ExportSanitizer? sanitizer = null)
    {
        ArgumentNullException.ThrowIfNull(exception);
        sanitizer ??= ExportSanitizer.ForCurrentEnvironment();

        var builder = new StringBuilder();
        builder.AppendLine("Linux Compat Checker crash report");
        builder.AppendLine(CultureInfo.InvariantCulture, $"Time:    {timestamp:yyyy-MM-dd HH:mm:ss zzz}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"Version: {sanitizer.SanitizeText(appVersion)}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"OS:      {System.Runtime.InteropServices.RuntimeInformation.OSDescription}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"Source:  {sanitizer.SanitizeText(source)}");

        var depth = 0;
        for (var current = exception; current is not null && depth <= MaxInnerExceptions; current = current.InnerException, depth++)
        {
            builder.AppendLine();
            builder.AppendLine(CultureInfo.InvariantCulture, $"{(depth == 0 ? "Exception" : "Inner exception")}: {current.GetType().FullName}");
            var message = sanitizer.SanitizeText(current.Message);
            builder.AppendLine(CultureInfo.InvariantCulture, $"Message: {(message.Length == 0 ? "(removed)" : message)}");

            foreach (var frame in SanitizeStackTrace(current.StackTrace, sanitizer))
            {
                builder.AppendLine(CultureInfo.InvariantCulture, $"  {frame}");
            }

            if (current is AggregateException aggregate && aggregate.InnerExceptions.Count > 1)
            {
                builder.AppendLine(CultureInfo.InvariantCulture, $"  (+{aggregate.InnerExceptions.Count - 1} more aggregated exception(s))");
            }
        }

        return builder.ToString();
    }

    /// <summary>Stack frames with source-file locations removed and remaining text sanitized.</summary>
    public static IReadOnlyList<string> SanitizeStackTrace(string? stackTrace, ExportSanitizer sanitizer)
    {
        ArgumentNullException.ThrowIfNull(sanitizer);
        if (string.IsNullOrWhiteSpace(stackTrace))
        {
            return [];
        }

        return stackTrace
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => SourceLocationRegex().Replace(line, string.Empty))
            // The sanitizer removes empty brackets left behind by stripped paths; keep "Method()" readable.
            .Select(line => sanitizer.SanitizeText(line.Replace("()", EmptyArgumentsPlaceholder, StringComparison.Ordinal))
                .Replace(EmptyArgumentsPlaceholder, "()", StringComparison.Ordinal))
            .Where(line => line.Length > 0)
            .Take(MaxFrames)
            .ToList();
    }

    // " in C:\Users\jdoe\src\File.cs:line 42" / " in /home/jdoe/File.cs:line 42" (any language: "in", "v", "bei", ...)
    [GeneratedRegex(@"\s+\S+\s+(?:[A-Za-z]:[\\/]|/|\\\\).*?(?::\S+ \d+)?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex SourceLocationRegex();
}
