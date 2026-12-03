using System.Windows;
using LinuxCompatChecker.Presentation.Services;
using LinuxCompatChecker.Presentation.ViewModels;
using Microsoft.Win32;

namespace LinuxCompatChecker.App.Services;

/// <summary>WPF implementation of <see cref="IDialogService"/>.</summary>
public sealed class WpfDialogService(SettingsService settings) : IDialogService
{
    /// <inheritdoc />
    public string? ShowSaveJsonDialog(string defaultFileName)
    {
        var dialog = new SaveFileDialog
        {
            FileName = defaultFileName,
            DefaultExt = ".json",
            Filter = "JSON files (*.json)|*.json",
            AddExtension = true,
            OverwritePrompt = true,
            Title = "Export Unknown apps",
        };

        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public void ShowSettings()
    {
        using var viewModel = new SettingsViewModel(settings);
        var window = new SettingsWindow { DataContext = viewModel, Owner = Application.Current.MainWindow };
        window.ShowDialog();
    }
}
