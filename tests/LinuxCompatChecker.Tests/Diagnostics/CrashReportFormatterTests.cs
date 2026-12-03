using System.Runtime.CompilerServices;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.Export;

namespace LinuxCompatChecker.Tests.Diagnostics;

public sealed class CrashReportFormatterTests
{
    private static readonly ExportSanitizer Sanitizer = new(["jdoe", "DESKTOP-7Q2X9AB", "CONTOSO"]);
    private static readonly DateTimeOffset Timestamp = new(2026, 12, 3, 14, 5, 9, TimeSpan.FromHours(1));

    private static readonly string[] Forbidden =
    [
        "jdoe", "DESKTOP-7Q2X9AB", "CONTOSO", @"C:\", "/home/", @"\\fileserver", "S-1-5-21",
        "jdoe@contoso.com", "3F2504E0-4F89-11D3-9A0C-0305E82C3301", ".cs:line", ":Zeile",
    ];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowFrom(string message) => throw new InvalidOperationException(message);

    private static Exception Thrown(string message, Exception? inner = null)
    {
        try
        {
            try
            {
                ThrowFrom(message);
            }
            catch (InvalidOperationException ex) when (inner is not null)
            {
                throw new AggregateException("Scan failed for CONTOSO\\jdoe", ex, inner);
            }
        }
        catch (Exception ex)
        {
            return ex;
        }

        throw new InvalidOperationException("unreachable");
    }

    [Fact]
    public void Report_contains_header_type_names_and_frames_without_personal_data()
    {
        var exception = Thrown(
            @"Could not read 'C:\Users\jdoe\AppData\Local\LinuxCompatChecker\settings.json' on DESKTOP-7Q2X9AB (S-1-5-21-1004336348-1177238915-682003330-512) for jdoe@contoso.com {3F2504E0-4F89-11D3-9A0C-0305E82C3301}",
            new IOException(@"Network path \\fileserver\home$\jdoe not found; see /home/jdoe/.config"));

        var report = CrashReportFormatter.Format(exception, "Dispatcher", Timestamp, "0.6.0", Sanitizer);

        Assert.StartsWith("Linux Compat Checker crash report", report, StringComparison.Ordinal);
        Assert.Contains("Time:    2026-12-03 14:05:09 +01:00", report, StringComparison.Ordinal);
        Assert.Contains("Version: 0.6.0", report, StringComparison.Ordinal);
        Assert.Contains("Source:  Dispatcher", report, StringComparison.Ordinal);
        Assert.Contains("Exception: System.AggregateException", report, StringComparison.Ordinal);
        Assert.Contains("Inner exception: System.InvalidOperationException", report, StringComparison.Ordinal);
        Assert.Contains("(+1 more aggregated exception(s))", report, StringComparison.Ordinal);
        Assert.Contains(nameof(ThrowFrom), report, StringComparison.Ordinal); // method names are kept
        Assert.Contains("Could not read", report, StringComparison.Ordinal);  // non-identifying words survive

        foreach (var forbidden in Forbidden)
        {
            Assert.DoesNotContain(forbidden, report, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Message_that_is_only_personal_data_is_marked_removed()
    {
        var report = CrashReportFormatter.Format(new IOException(@"C:\Users\jdoe\NTUSER.DAT"), "AppDomain", Timestamp, "0.6.0", Sanitizer);

        Assert.Contains("Message: (removed)", report, StringComparison.Ordinal);
        Assert.DoesNotContain("NTUSER", report, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"   at LinuxCompatChecker.App.Foo.Bar() in C:\Users\jdoe\src\linux-compat\Foo.cs:line 42", "at LinuxCompatChecker.App.Foo.Bar()")]
    [InlineData(@"   bei LinuxCompatChecker.App.Foo.Bar() in D:\a\linux-compat\Foo.cs:Zeile 42", "bei LinuxCompatChecker.App.Foo.Bar()")]
    [InlineData("   at LinuxCompatChecker.Core.Baz.Qux(String path) in /home/jdoe/src/Baz.cs:line 7", "at LinuxCompatChecker.Core.Baz.Qux(String path)")]
    [InlineData(@"   at Foo.Bar() in \\fileserver\src\Foo.cs:line 1", "at Foo.Bar()")]
    [InlineData("   at System.IO.File.ReadAllText(String path)", "at System.IO.File.ReadAllText(String path)")]
    [InlineData("   at Foo.Load(String jdoe)", "at Foo.Load(String )")]
    public void Stack_frames_lose_source_locations_and_identities(string frame, string expected)
    {
        Assert.Equal([expected], CrashReportFormatter.SanitizeStackTrace(frame, Sanitizer));
    }

    [Fact]
    public void Stack_traces_are_capped()
    {
        var trace = string.Join('\n', Enumerable.Range(0, 100).Select(i => $"   at Frame{i}()"));

        Assert.Equal(CrashReportFormatter.MaxFrames, CrashReportFormatter.SanitizeStackTrace(trace, Sanitizer).Count);
        Assert.Empty(CrashReportFormatter.SanitizeStackTrace(null, Sanitizer));
    }

    [Fact]
    public void Inner_exception_depth_is_capped()
    {
        Exception exception = new InvalidOperationException("leaf");
        for (var i = 0; i < 20; i++)
        {
            exception = new InvalidOperationException($"level {i}", exception);
        }

        var report = CrashReportFormatter.Format(exception, "TaskScheduler", Timestamp, "0.6.0", Sanitizer);

        Assert.Equal(CrashReportFormatter.MaxInnerExceptions, report.Split("Inner exception:").Length - 1);
    }

    [Fact]
    public void Default_sanitizer_strips_the_current_user_and_machine()
    {
        var exception = new InvalidOperationException($"Failed for {Environment.UserName} on {Environment.MachineName}");

        var report = CrashReportFormatter.Format(exception, "Dispatcher", Timestamp, "0.6.0");

        if (Environment.UserName.Length >= ExportSanitizer.MinSensitiveTokenLength)
        {
            Assert.DoesNotContain($"Failed for {Environment.UserName}", report, StringComparison.OrdinalIgnoreCase);
        }

        if (Environment.MachineName.Length >= ExportSanitizer.MinSensitiveTokenLength)
        {
            Assert.DoesNotContain($"on {Environment.MachineName}", report, StringComparison.OrdinalIgnoreCase);
        }
    }
}
