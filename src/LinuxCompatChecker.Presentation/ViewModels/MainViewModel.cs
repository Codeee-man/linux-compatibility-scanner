using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Presentation.Mvvm;
using LinuxCompatChecker.Presentation.Services;

namespace LinuxCompatChecker.Presentation.ViewModels;

/// <summary>
/// View model of the main window: scan lifecycle, status/type/text filters, Unknown selection, the contextual
/// primary action, the LOG drawer and the sanitized export. Contains no WPF types.
/// Nothing is scanned and no network request is made until the user starts a scan.
/// </summary>
public sealed class MainViewModel : ObservableObject, IDisposable
{
    /// <summary>Maximum number of entries kept in the LOG drawer.</summary>
    public const int MaxLogEntries = 2000;

    /// <summary>Default export file name.</summary>
    public const string DefaultExportFileName = "unknown-apps.json";

    /// <summary>
    /// Minimum interval between progress redraws within one phase. Phase changes and the final item of a phase are
    /// always shown, so the UI stays responsive on machines with thousands of entries without losing state.
    /// </summary>
    public static readonly TimeSpan ProgressThrottle = TimeSpan.FromMilliseconds(80);

    private static readonly CompatibilityStatus?[] StatusFilterOrder =
        [null, CompatibilityStatus.Full, CompatibilityStatus.Partial, CompatibilityStatus.Bad, CompatibilityStatus.None, CompatibilityStatus.Unknown];

    private readonly IScanService _scanService;
    private readonly SettingsService _settings;
    private readonly IDialogService _dialogs;
    private readonly IExportService _exportService;
    private readonly IUrlLauncher _urlLauncher;
    private readonly IUiDispatcher _dispatcher;

    private List<ScanResultRowViewModel> _rows = [];
    private IReadOnlyList<ScanResultRowViewModel> _visibleRows = [];
    private ScanState _state = ScanState.Idle;
    private CompatibilityStatus? _statusFilter;
    private ItemTypeFilter _typeFilter = ItemTypeFilter.All;
    private string _searchText = string.Empty;
    private bool _isLogOpen;
    private string _statusPrompt = "Ready.";
    private double _progressValue;
    private bool _isProgressIndeterminate;
    private string _progressText = string.Empty;
    private int _selectedUnknownCount;
    private int _unknownCount;
    private CancellationTokenSource? _scanCts;
    private int _scanGeneration;
    private readonly TimeProvider _timeProvider;
    private ScanPhase _lastPhase;
    private DateTimeOffset _lastProgressRedraw = DateTimeOffset.MinValue;
    private int _lastPhaseCompleted;

    /// <summary>Creates the view model.</summary>
    public MainViewModel(
        IScanService scanService,
        SettingsService settings,
        IDialogService dialogs,
        IExportService exportService,
        IUrlLauncher urlLauncher,
        IUiDispatcher dispatcher,
        TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _scanService = scanService ?? throw new ArgumentNullException(nameof(scanService));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _exportService = exportService ?? throw new ArgumentNullException(nameof(exportService));
        _urlLauncher = urlLauncher ?? throw new ArgumentNullException(nameof(urlLauncher));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

        StatusFilters = StatusFilterOrder
            .Select(status => new FilterOptionViewModel(status?.ToString().ToUpperInvariant() ?? "ALL", showCount: true, () => StatusFilter = status))
            .ToList();
        TypeFilters = Enum.GetValues<ItemTypeFilter>()
            .Select(type => new FilterOptionViewModel(type.ToString().ToUpperInvariant(), showCount: false, () => TypeFilter = type))
            .ToList();

        ScanCommand = new AsyncRelayCommand(ScanAsync, () => !IsScanning);
        ExportCommand = new AsyncRelayCommand(ExportAsync, () => CanExport);
        PrimaryActionCommand = new AsyncRelayCommand(RunPrimaryActionAsync, () => !IsScanning);
        TopActionCommand = new RelayCommand(RunTopAction);
        CancelCommand = new RelayCommand(Cancel, () => IsScanning);
        ClearLogCommand = new RelayCommand(() => LogEntries.Clear());
        OpenSettingsCommand = new RelayCommand(() => _dialogs.ShowSettings());

        _scanService.Log.EventLogged += OnLogEvent;
        UpdateFilterState();
    }

    // ---------------------------------------------------------------- state

    /// <summary>Current lifecycle state.</summary>
    public ScanState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IsScanning));
                OnPropertyChanged(nameof(HasResults));
                if (value != ScanState.Scanning)
                {
                    IsProgressIndeterminate = false;
                }

                RaiseActionState();
            }
        }
    }

    /// <summary><see langword="true"/> while a scan runs.</summary>
    public bool IsScanning => State == ScanState.Scanning;

    /// <summary><see langword="true"/> once a scan completed (even with zero items).</summary>
    public bool HasResults => State == ScanState.Completed;

    /// <summary>Terminal status prompt text (the view renders the leading <c>&gt;</c>).</summary>
    public string StatusPrompt
    {
        get => _statusPrompt;
        private set => SetProperty(ref _statusPrompt, value);
    }

    /// <summary>Overall scan progress, 0–100.</summary>
    public double ProgressValue
    {
        get => _progressValue;
        private set => SetProperty(ref _progressValue, value);
    }

    /// <summary>
    /// <see langword="true"/> while the total is not yet known (scanner, merge and anti-cheat phases); the view shows a
    /// moving block instead of a fill.
    /// </summary>
    public bool IsProgressIndeterminate
    {
        get => _isProgressIndeterminate;
        private set => SetProperty(ref _isProgressIndeterminate, value);
    }

    /// <summary>Numeric progress readout next to the bar, e.g. <c>75 / 201</c>; empty while the total is unknown.</summary>
    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    // ---------------------------------------------------------------- results & filters

    /// <summary>All result rows of the last scan.</summary>
    public IReadOnlyList<ScanResultRowViewModel> AllRows => _rows;

    /// <summary>Rows matching the active status, type and text filters.</summary>
    public IReadOnlyList<ScanResultRowViewModel> VisibleRows
    {
        get => _visibleRows;
        private set
        {
            if (SetProperty(ref _visibleRows, value))
            {
                OnPropertyChanged(nameof(IsEmptyStateVisible));
                OnPropertyChanged(nameof(EmptyStateMessage));
            }
        }
    }

    /// <summary>Status filter tabs: ALL, FULL, PARTIAL, BAD, NONE, UNKNOWN with live counts.</summary>
    public IReadOnlyList<FilterOptionViewModel> StatusFilters { get; }

    /// <summary>Type filter tabs: ALL, APPS, GAMES.</summary>
    public IReadOnlyList<FilterOptionViewModel> TypeFilters { get; }

    /// <summary>Active status filter; <see langword="null"/> shows all statuses.</summary>
    public CompatibilityStatus? StatusFilter
    {
        get => _statusFilter;
        set
        {
            if (SetProperty(ref _statusFilter, value))
            {
                UpdateFilterState();
            }
        }
    }

    /// <summary>Active type filter.</summary>
    public ItemTypeFilter TypeFilter
    {
        get => _typeFilter;
        set
        {
            if (SetProperty(ref _typeFilter, value))
            {
                UpdateFilterState();
            }
        }
    }

    /// <summary>Live text filter on name and publisher (case-insensitive).</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
            {
                UpdateFilterState();
            }
        }
    }

    /// <summary>Whether the centered terminal message replaces the list.</summary>
    public bool IsEmptyStateVisible => VisibleRows.Count == 0;

    /// <summary>Centered terminal message for empty states (the view renders the leading <c>&gt;</c>).</summary>
    public string EmptyStateMessage => State switch
    {
        ScanState.Idle => "No scan data — click [ Scan System ] to inspect installed apps & games.",
        ScanState.Scanning => "Scanning installed apps & games...",
        ScanState.Cancelled => "Scan cancelled — click [ Scan System ] to start again.",
        ScanState.Failed => "Scan failed — open [ LOG ] for details.",
        _ when _rows.Count == 0 => "No installed apps or games found.",
        _ => "No items match the current filters.",
    };

    // ---------------------------------------------------------------- selection

    /// <summary>Number of Unknown items in the last scan.</summary>
    public int UnknownCount
    {
        get => _unknownCount;
        private set => SetProperty(ref _unknownCount, value);
    }

    /// <summary>Number of Unknown items selected for export.</summary>
    public int SelectedUnknownCount
    {
        get => _selectedUnknownCount;
        private set
        {
            if (SetProperty(ref _selectedUnknownCount, value))
            {
                OnPropertyChanged(nameof(AreAllUnknownSelected));
                RaiseActionState();
            }
        }
    }

    /// <summary>Whether any Unknown items exist (enables the bulk checkbox).</summary>
    public bool HasUnknown => UnknownCount > 0;

    /// <summary>Bulk checkbox label, e.g. <c>Select all unknown (11)</c>.</summary>
    public string SelectAllUnknownLabel => $"Select all unknown ({UnknownCount.ToString(CultureInfo.InvariantCulture)})";

    /// <summary>Bulk selection of every Unknown item.</summary>
    public bool AreAllUnknownSelected
    {
        get => UnknownCount > 0 && SelectedUnknownCount == UnknownCount;
        set => SelectAllUnknown(value);
    }

    // ---------------------------------------------------------------- actions

    /// <summary>Label of the primary CTA: <c>Scan System</c>, <c>Scanning...</c>, <c>Export Unknown (N)</c> or <c>Rescan</c>.</summary>
    public string PrimaryActionLabel => State switch
    {
        ScanState.Scanning => "Scanning...",
        ScanState.Completed when SelectedUnknownCount > 0 => $"Export Unknown ({SelectedUnknownCount.ToString(CultureInfo.InvariantCulture)})",
        ScanState.Completed => "Rescan",
        _ => "Scan System",
    };

    /// <summary>
    /// <see langword="true"/> when the CTA is the clear next step (<c>Scan System</c> before a scan, or
    /// <c>Export Unknown (N)</c>): the view renders it as a solid accent button. Otherwise (<c>Rescan</c>,
    /// <c>Scanning...</c>) it is rendered as a quiet secondary button.
    /// </summary>
    public bool IsPrimaryActionEmphasized => State switch
    {
        ScanState.Scanning => false,
        ScanState.Completed => SelectedUnknownCount > 0,
        _ => true,
    };

    /// <summary>Label of the contextual top-bar action: <c>SCAN</c>, <c>CANCEL</c> or <c>RESCAN</c>.</summary>
    public string TopActionLabel => State switch
    {
        ScanState.Scanning => "CANCEL",
        ScanState.Completed => "RESCAN",
        _ => "SCAN",
    };

    /// <summary>Whether the export can run (completed scan with at least one selected Unknown item).</summary>
    public bool CanExport => State == ScanState.Completed && SelectedUnknownCount > 0;

    /// <summary>Starts a scan.</summary>
    public AsyncRelayCommand ScanCommand { get; }

    /// <summary>Exports the selected Unknown items.</summary>
    public AsyncRelayCommand ExportCommand { get; }

    /// <summary>Primary CTA: export when Unknown items are selected, otherwise scan.</summary>
    public AsyncRelayCommand PrimaryActionCommand { get; }

    /// <summary>Top-bar action: cancel while scanning, otherwise (re)scan.</summary>
    public ICommand TopActionCommand { get; }

    /// <summary>Cancels the running scan.</summary>
    public RelayCommand CancelCommand { get; }

    /// <summary>Clears the LOG drawer.</summary>
    public ICommand ClearLogCommand { get; }

    /// <summary>Opens the <c>[ SETTINGS ]</c> dialog.</summary>
    public ICommand OpenSettingsCommand { get; }

    // ---------------------------------------------------------------- log drawer

    /// <summary>Live scan log entries (oldest first, capped at <see cref="MaxLogEntries"/>).</summary>
    public ObservableCollection<ScanLogEvent> LogEntries { get; } = [];

    /// <summary>Whether the LOG drawer is open.</summary>
    public bool IsLogOpen
    {
        get => _isLogOpen;
        set => SetProperty(ref _isLogOpen, value);
    }

    // ---------------------------------------------------------------- operations

    /// <summary>Runs a scan using the current settings (offline mode, auto-open log).</summary>
    public async Task ScanAsync()
    {
        if (IsScanning)
        {
            return;
        }

        var generation = ++_scanGeneration;
        using var cts = new CancellationTokenSource();
        _scanCts = cts;

        LoadResults([]);
        _lastPhase = ScanPhase.Scanning;
        _lastPhaseCompleted = -1;
        ProgressValue = 0;
        ProgressText = string.Empty;
        StatusPrompt = "Starting scan...";
        State = ScanState.Scanning;
        IsProgressIndeterminate = true;
        OnPropertyChanged(nameof(EmptyStateMessage));

        var settings = _settings.Current;
        if (settings.AutoOpenLogOnScan)
        {
            IsLogOpen = true;
        }

        var options = new ScanOptions { OfflineMode = settings.OfflineMode };
        var progress = new DispatchingProgress(_dispatcher, p => OnProgress(generation, p));

        try
        {
            // Always leave the UI thread: even a scan service that blocks synchronously cannot freeze the window.
            // The continuation resumes on the UI context to update bound state.
            var token = cts.Token;
            var results = await Task.Run(() => _scanService.ScanAsync(options, progress, token), token);
            LoadResults(results);
            ProgressValue = 100;
            var total = results.Count.ToString(CultureInfo.InvariantCulture);
            ProgressText = $"{total} / {total}";
            State = ScanState.Completed;
            StatusPrompt = $"Complete: {total} items — {UnknownCount.ToString(CultureInfo.InvariantCulture)} unknown";
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            State = ScanState.Cancelled;
            ProgressValue = 0;
            ProgressText = string.Empty;
            StatusPrompt = "Scan cancelled.";
        }
        catch (Exception ex)
        {
            State = ScanState.Failed;
            ProgressValue = 0;
            ProgressText = string.Empty;
            StatusPrompt = "Scan failed — see log.";
            _scanService.Log.Error($"Scan failed ({ex.GetType().Name})");
        }
        finally
        {
            _scanCts = null;
            OnPropertyChanged(nameof(EmptyStateMessage));
            RaiseActionState();
        }
    }

    /// <summary>Requests cancellation of the running scan.</summary>
    public void Cancel()
    {
        if (_scanCts is { IsCancellationRequested: false } cts)
        {
            StatusPrompt = "Cancelling...";
            cts.Cancel();
        }
    }

    /// <summary>Exports selected Unknown items to a user-chosen JSON file.</summary>
    public async Task ExportAsync()
    {
        var selected = _rows.Where(r => r.IsSelected && r.IsUnknown).Select(r => r.Result).ToList();
        if (!CanExport || selected.Count == 0)
        {
            return;
        }

        var path = _dialogs.ShowSaveJsonDialog(DefaultExportFileName);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var count = await _exportService.ExportAsync(path, selected, CancellationToken.None);
            var countText = count.ToString(CultureInfo.InvariantCulture);
            // Only the file name is logged: full paths can contain the user name.
            _scanService.Log.Success($"Exported {countText} unknown entr{(count == 1 ? "y" : "ies")} to {Path.GetFileName(path)}");
            StatusPrompt = $"Exported {countText} unknown entr{(count == 1 ? "y" : "ies")} to JSON.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _scanService.Log.Error($"Export failed ({ex.GetType().Name})");
            StatusPrompt = "Export failed — see log.";
        }
    }

    /// <summary>
    /// Shows a clean error state after an unexpected exception (wired to the app's global exception handlers). Only the
    /// exception type is logged; the sanitized details are in the local crash log.
    /// </summary>
    public void ReportUnexpectedError(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var typeName = exception.GetType().Name;
        _dispatcher.Post(() =>
        {
            _scanService.Log.Error($"Unexpected error ({typeName}); details saved to crash.log");
            StatusPrompt = "Unexpected error — details saved to crash.log.";
        });
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _scanService.Log.EventLogged -= OnLogEvent;
        _scanCts?.Cancel();
    }

    private Task RunPrimaryActionAsync() => CanExport ? ExportAsync() : ScanAsync();

    private void RunTopAction()
    {
        if (IsScanning)
        {
            Cancel();
        }
        else
        {
            _ = ScanAsync();
        }
    }

    private void SelectAllUnknown(bool selected)
    {
        foreach (var row in _rows.Where(r => r.IsUnknown))
        {
            row.SetSelected(selected);
        }

        UpdateSelectionState();
    }

    private void OnRowSelectionChanged(ScanResultRowViewModel row) => UpdateSelectionState();

    private void UpdateSelectionState()
    {
        SelectedUnknownCount = _rows.Count(r => r.IsUnknown && r.IsSelected);
        OnPropertyChanged(nameof(AreAllUnknownSelected));
    }

    private void LoadResults(IReadOnlyList<CompatibilityResult> results)
    {
        _rows = results.Select(r => new ScanResultRowViewModel(r, _urlLauncher, OnRowSelectionChanged)).ToList();
        UnknownCount = _rows.Count(r => r.IsUnknown);
        OnPropertyChanged(nameof(AllRows));
        OnPropertyChanged(nameof(HasUnknown));
        OnPropertyChanged(nameof(SelectAllUnknownLabel));
        UpdateSelectionState();
        UpdateFilterState();
    }

    private void UpdateFilterState()
    {
        var typeMatched = _rows.Where(MatchesType).Where(MatchesSearch).ToList();

        for (var i = 0; i < StatusFilters.Count; i++)
        {
            var status = StatusFilterOrder[i];
            StatusFilters[i].Count = status is null ? typeMatched.Count : typeMatched.Count(r => r.Status == status);
            StatusFilters[i].IsActive = status == _statusFilter;
        }

        foreach (var (option, type) in TypeFilters.Zip(Enum.GetValues<ItemTypeFilter>()))
        {
            option.IsActive = type == _typeFilter;
        }

        VisibleRows = typeMatched.Where(r => _statusFilter is null || r.Status == _statusFilter).ToList();
        OnPropertyChanged(nameof(IsEmptyStateVisible));
        OnPropertyChanged(nameof(EmptyStateMessage));
    }

    private bool MatchesType(ScanResultRowViewModel row) => _typeFilter switch
    {
        ItemTypeFilter.Apps => !row.IsGame,
        ItemTypeFilter.Games => row.IsGame,
        _ => true,
    };

    private bool MatchesSearch(ScanResultRowViewModel row)
    {
        var query = _searchText.Trim();
        return query.Length == 0 || row.SearchKey.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private void OnProgress(int generation, ScanProgress progress)
    {
        // Ignore late or out-of-order reports (lookups complete concurrently).
        if (generation != _scanGeneration || !IsScanning || progress.Phase == ScanPhase.Completed)
        {
            return;
        }

        if (progress.Phase < _lastPhase || (progress.Phase == _lastPhase && progress.Completed < _lastPhaseCompleted))
        {
            return;
        }

        // Throttle redraws within a phase; phase transitions and the last item of a phase always pass.
        var now = _timeProvider.GetUtcNow();
        var isPhaseChange = progress.Phase != _lastPhase || _lastPhaseCompleted < 0;
        var isPhaseEnd = progress.Total > 0 && progress.Completed >= progress.Total;
        if (!isPhaseChange && !isPhaseEnd && now - _lastProgressRedraw < ProgressThrottle)
        {
            return;
        }

        _lastProgressRedraw = now;

        _lastPhase = progress.Phase;
        _lastPhaseCompleted = progress.Completed;

        var fraction = progress.Fraction;
        var counts = $"{progress.Completed.ToString(CultureInfo.InvariantCulture)} / {progress.Total.ToString(CultureInfo.InvariantCulture)}";
        (ProgressValue, StatusPrompt) = progress.Phase switch
        {
            ScanPhase.Scanning => (20 * fraction, $"{progress.Message}..."),
            ScanPhase.Deduplicating => (22d, "Merging duplicates..."),
            ScanPhase.LoadingAntiCheatData => (24 + (3 * fraction), "Loading anti-cheat data..."),
            ScanPhase.LoadingCatalogs => (27 + (3 * fraction), "Loading official catalogs..."),
            _ => (30 + (70 * fraction), $"Scanning {counts} items..."),
        };

        // The item total is only known once compatibility resolution starts.
        IsProgressIndeterminate = progress.Phase != ScanPhase.Resolving;
        ProgressText = progress.Phase == ScanPhase.Resolving ? counts : string.Empty;
    }

    private void OnLogEvent(object? sender, ScanLogEvent entry) => _dispatcher.Post(() =>
    {
        LogEntries.Add(entry);
        while (LogEntries.Count > MaxLogEntries)
        {
            LogEntries.RemoveAt(0);
        }
    });

    private void RaiseActionState()
    {
        OnPropertyChanged(nameof(PrimaryActionLabel));
        OnPropertyChanged(nameof(IsPrimaryActionEmphasized));
        OnPropertyChanged(nameof(TopActionLabel));
        OnPropertyChanged(nameof(CanExport));
        ScanCommand.RaiseCanExecuteChanged();
        ExportCommand.RaiseCanExecuteChanged();
        PrimaryActionCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
    }

    private sealed class DispatchingProgress(IUiDispatcher dispatcher, Action<ScanProgress> handler) : IProgress<ScanProgress>
    {
        public void Report(ScanProgress value) => dispatcher.Post(() => handler(value));
    }
}
