using System.Globalization;
using System.Windows.Input;
using LinuxCompatChecker.Presentation.Mvvm;

namespace LinuxCompatChecker.Presentation.ViewModels;

/// <summary>One flat filter tab, e.g. <c>FULL (12)</c> or <c>GAMES</c>.</summary>
public sealed class FilterOptionViewModel : ObservableObject
{
    private int _count;
    private bool _isActive;

    /// <summary>Creates a filter option.</summary>
    public FilterOptionViewModel(string label, bool showCount, Action select)
    {
        ArgumentNullException.ThrowIfNull(select);
        Label = label;
        ShowCount = showCount;
        SelectCommand = new RelayCommand(select);
    }

    /// <summary>UPPERCASE label without count.</summary>
    public string Label { get; }

    /// <summary>Whether the live count is part of <see cref="DisplayText"/>.</summary>
    public bool ShowCount { get; }

    /// <summary>Number of items matching this filter.</summary>
    public int Count
    {
        get => _count;
        set
        {
            if (SetProperty(ref _count, value))
            {
                OnPropertyChanged(nameof(DisplayText));
            }
        }
    }

    /// <summary>Text shown on the tab, e.g. <c>FULL (12)</c>.</summary>
    public string DisplayText => ShowCount ? $"{Label} ({Count.ToString(CultureInfo.InvariantCulture)})" : Label;

    /// <summary>Whether this filter is currently applied.</summary>
    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }

    /// <summary>Activates this filter.</summary>
    public ICommand SelectCommand { get; }
}
