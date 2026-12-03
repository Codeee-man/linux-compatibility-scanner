using System.IO;
using System.Reflection;
using LinuxCompatChecker.Core.Diagnostics;

namespace LinuxCompatChecker.App.Services;

/// <summary>
/// Writes the latest sanitized crash summary to <c>%LOCALAPPDATA%\LinuxCompatChecker\crash.log</c> (overwritten each
/// time). The content comes from <see cref="CrashReportFormatter"/>: no paths, user/machine names or other PII.
/// The file stays on this machine; nothing is uploaded or reported anywhere.
/// </summary>
public static class CrashLogWriter
{
    /// <summary>Crash log file name.</summary>
    public const string FileName = "crash.log";

    /// <summary>Full path of the crash log (local only).</summary>
    public static string CrashLogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LinuxCompatChecker",
        FileName);

    /// <summary>Writes the crash summary; never throws.</summary>
    /// <returns><see langword="true"/> if the file was written.</returns>
    public static bool TryWrite(Exception exception, string source)
    {
        try
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "unknown";
            var report = CrashReportFormatter.Format(exception, source, DateTimeOffset.Now, version);
            Directory.CreateDirectory(Path.GetDirectoryName(CrashLogPath)!);
            File.WriteAllText(CrashLogPath, report);
            return true;
        }
        catch
        {
            // Crash logging must never cause a second crash.
            return false;
        }
    }
}
