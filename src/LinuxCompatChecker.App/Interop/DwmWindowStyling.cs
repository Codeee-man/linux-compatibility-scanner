using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Theming;
using LinuxCompatChecker.Presentation.Services;

namespace LinuxCompatChecker.App.Interop;

/// <summary>
/// Best-effort flat dark styling of the native title bar (Windows 10 20H1+ / Windows 11): dark mode, square corners,
/// background-colored caption, accent-dim caption text and an accent-tinted 1px window border. The colors follow the
/// active accent preset and are re-applied whenever settings change. Only affects this app's own windows; failures on
/// older Windows versions are ignored.
/// </summary>
internal static class DwmWindowStyling
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    private const int DwmwcpDoNotRound = 1;

    /// <summary>Styles <paramref name="window"/> now (once its handle exists) and on every settings change until it closes.</summary>
    public static void Attach(Window window, SettingsService settings)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(settings);

        void OnSettingsChanged(object? sender, AppSettings value) =>
            window.Dispatcher.BeginInvoke(() => Apply(window, value.AccentPreset));

        window.SourceInitialized += (_, _) => Apply(window, settings.Current.AccentPreset);
        settings.SettingsChanged += OnSettingsChanged;
        window.Closed += (_, _) => settings.SettingsChanged -= OnSettingsChanged;
    }

    private static void Apply(Window window, AccentPreset accent)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            return;
        }

        var shades = ThemePalette.GetAccentShades(accent);
        Set(hwnd, DwmwaUseImmersiveDarkMode, 1);
        Set(hwnd, DwmwaWindowCornerPreference, DwmwcpDoNotRound);
        Set(hwnd, DwmwaCaptionColor, ToColorRef(ThemePalette.Background));
        Set(hwnd, DwmwaTextColor, ToColorRef(shades.Dim));
        Set(hwnd, DwmwaBorderColor, ToColorRef(shades.Border));
    }

    private static int ToColorRef(string hex)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        return c.R | (c.G << 8) | (c.B << 16);
    }

    private static void Set(IntPtr hwnd, int attribute, int value) =>
        _ = DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
