using System.Globalization;
using System.Windows.Input;
using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Scanning;
using LinuxCompatChecker.Core.Theming;
using LinuxCompatChecker.Presentation.Mvvm;
using LinuxCompatChecker.Presentation.Services;

namespace LinuxCompatChecker.Presentation.ViewModels;

/// <summary>One row of the results workspace.</summary>
public sealed class ScanResultRowViewModel : ObservableObject
{
    private const string Separator = " · ";

    private readonly Action<ScanResultRowViewModel>? _selectionChanged;
    private bool _isSelected;

    /// <summary>Creates a row.</summary>
    /// <param name="result">Compatibility result.</param>
    /// <param name="urlLauncher">Launcher for the <c>SOURCE ↗</c> link.</param>
    /// <param name="selectionChanged">Callback after the user toggles the export checkbox.</param>
    public ScanResultRowViewModel(CompatibilityResult result, IUrlLauncher urlLauncher, Action<ScanResultRowViewModel>? selectionChanged = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(urlLauncher);
        Result = result;
        _selectionChanged = selectionChanged;

        SourceUrl = SafeUrl.TryCreate(result.SourceUrl, out var uri) ? uri.AbsoluteUri : null;
        OpenSourceCommand = new RelayCommand(() => urlLauncher.TryOpen(SourceUrl), () => SourceUrl is not null);
        Metadata = BuildMetadata(result);
        SearchKey = $"{result.App.DisplayName}\n{result.App.Publisher}";
    }

    /// <summary>Underlying result.</summary>
    public CompatibilityResult Result { get; }

    /// <summary>Display name.</summary>
    public string DisplayName => Result.App.DisplayName;

    /// <summary>Compatibility status.</summary>
    public CompatibilityStatus Status => Result.Status;

    /// <summary>UPPERCASE badge text.</summary>
    public string StatusLabel => ThemePalette.GetStatusLabel(Status);

    /// <summary><see langword="true"/> for games.</summary>
    public bool IsGame => Result.App.Type == AppItemType.Game;

    /// <summary>
    /// Dim metadata subline, e.g. <c>APP · Publisher · note</c>, <c>GAME · Steam ID 730 · ProtonDB: Gold</c>,
    /// <c>GAME · GOG ID 1207658924 · Official native Linux build on GOG</c> or <c>GAME · Epic Games · note</c>.
    /// </summary>
    public string Metadata { get; }

    /// <summary>Validated https source URL, or <see langword="null"/>.</summary>
    public string? SourceUrl { get; }

    /// <summary>Whether a <c>SOURCE ↗</c> link is shown.</summary>
    public bool HasSource => SourceUrl is not null;

    /// <summary>Opens <see cref="SourceUrl"/> in the default browser.</summary>
    public ICommand OpenSourceCommand { get; }

    /// <summary><see langword="true"/> for Unknown items, which can be selected for export.</summary>
    public bool IsUnknown => Status == CompatibilityStatus.Unknown;

    /// <summary>Resolved (non-Unknown) rows are dimmed so actionable rows stand out.</summary>
    public bool IsDimmed => !IsUnknown;

    /// <summary>Export checkbox state; only Unknown rows can be selected.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetSelected(value))
            {
                _selectionChanged?.Invoke(this);
            }
        }
    }

    internal string SearchKey { get; }

    /// <summary>Sets the selection without notifying the parent (bulk operations).</summary>
    internal bool SetSelected(bool value) => (IsUnknown || !value) && SetProperty(ref _isSelected, value, nameof(IsSelected));

    private static string BuildMetadata(CompatibilityResult result)
    {
        var parts = new List<string> { result.App.Type == AppItemType.Game ? "GAME" : "APP" };
        if (result.App.SteamAppId is { } appId)
        {
            parts.Add("Steam ID " + appId.ToString(CultureInfo.InvariantCulture));
        }
        else if (result.App.GogGameId is { } gogId)
        {
            parts.Add("GOG ID " + gogId);
        }
        else if (result.App.EpicAppName is not null)
        {
            parts.Add(CompatibilitySources.EpicGames);
        }
        else if (!string.IsNullOrWhiteSpace(result.App.Publisher))
        {
            parts.Add(result.App.Publisher.Trim());
        }

        if (!string.IsNullOrWhiteSpace(result.Notes))
        {
            parts.Add(result.Notes.Trim());
        }

        return string.Join(Separator, parts);
    }
}
