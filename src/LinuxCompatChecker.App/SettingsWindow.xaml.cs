using System.Windows;
using LinuxCompatChecker.App.Interop;

namespace LinuxCompatChecker.App;

/// <summary>
/// Compact modal settings dialog. Behavior lives in <c>SettingsViewModel</c>; the CLOSE button is both the
/// default and the cancel button, so Enter and Esc close the dialog.
/// </summary>
public partial class SettingsWindow : Window
{
    /// <summary>Creates the dialog.</summary>
    public SettingsWindow()
    {
        InitializeComponent();
        DwmWindowStyling.Attach(this, App.Current.SettingsService);
    }
}
