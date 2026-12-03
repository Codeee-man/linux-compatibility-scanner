using System.Collections.Specialized;
using System.Windows;
using LinuxCompatChecker.App.Interop;
using LinuxCompatChecker.Presentation.ViewModels;

namespace LinuxCompatChecker.App;

/// <summary>
/// Main window. All behavior lives in <see cref="MainViewModel"/>; code-behind only applies the accent-tinted native
/// caption and keeps the LOG drawer scrolled to the newest entry.
/// </summary>
public partial class MainWindow : Window
{
    private MainViewModel? _viewModel;

    /// <summary>Creates the window.</summary>
    public MainWindow()
    {
        InitializeComponent();
        DwmWindowStyling.Attach(this, App.Current.SettingsService);
        DataContextChanged += OnDataContextChanged;
        Closed += (_, _) => Detach();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        Detach();
        _viewModel = e.NewValue as MainViewModel;
        if (_viewModel is not null)
        {
            _viewModel.LogEntries.CollectionChanged += OnLogEntriesChanged;
        }
    }

    private void Detach()
    {
        if (_viewModel is not null)
        {
            _viewModel.LogEntries.CollectionChanged -= OnLogEntriesChanged;
            _viewModel = null;
        }
    }

    private void OnLogEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add && LogList.Items.Count > 0)
        {
            LogList.ScrollIntoView(LogList.Items[^1]);
        }
    }
}
