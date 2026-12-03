using System.ComponentModel;
using System.Diagnostics;
using LinuxCompatChecker.Presentation.Services;

namespace LinuxCompatChecker.App.Services;

/// <summary>
/// Opens links in the default browser. The URL is re-validated with <see cref="SafeUrl"/> (well-formed, absolute,
/// <c>https://</c> only) immediately before <see cref="Process.Start(ProcessStartInfo)"/> with
/// <c>UseShellExecute = true</c>, and only the normalized <see cref="Uri.AbsoluteUri"/> is passed to the shell.
/// </summary>
public sealed class ShellUrlLauncher : IUrlLauncher
{
    /// <inheritdoc />
    public bool TryOpen(string? url)
    {
        if (!SafeUrl.TryCreate(url, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
