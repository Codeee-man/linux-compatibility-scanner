using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Presentation.Services;
using LinuxCompatChecker.Presentation.ViewModels;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Presentation;

public sealed class MainViewModelTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "lcc-vm-" + Guid.NewGuid().ToString("N"));
    private readonly FakeScanService _scan = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly RecordingExportService _export = new();
    private readonly RecordingUrlLauncher _launcher = new();
    private readonly SettingsService _settings;

    public MainViewModelTests()
    {
        _settings = new SettingsService(Path.Combine(_directory, "settings.json"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    internal static CompatibilityResult Result(string name, CompatibilityStatus status, string? publisher = null, int? steamAppId = null, string notes = "", string? sourceUrl = null) => new()
    {
        App = steamAppId is { } id ? Apps.Steam(id, name) : Apps.Registry(name, publisher),
        Status = status,
        Notes = notes,
        SourceName = "test",
        SourceUrl = sourceUrl,
    };

    internal static IReadOnlyList<CompatibilityResult> SampleResults() =>
    [
        Result("Google Chrome", CompatibilityStatus.Full, "Google LLC", notes: "Native", sourceUrl: "https://www.google.com/chrome/"),
        Result("Discord", CompatibilityStatus.Full, "Discord Inc."),
        Result("Notepad++", CompatibilityStatus.Partial, "Notepad++ Team"),
        Result("Autodesk Fusion", CompatibilityStatus.Bad, "Autodesk, Inc."),
        Result("Microsoft PowerToys", CompatibilityStatus.None, "Microsoft Corporation"),
        Result("ELDEN RING", CompatibilityStatus.Full, steamAppId: 1245620, notes: "ProtonDB: Gold"),
        Result("PUBG: BATTLEGROUNDS", CompatibilityStatus.None, steamAppId: 578080),
        Result("Some Obscure Tool", CompatibilityStatus.Unknown, "Acme Corp"),
        Result("Another Utility", CompatibilityStatus.Unknown, "Acme Corp"),
        Result("Brand New Game", CompatibilityStatus.Unknown, steamAppId: 999001),
    ];

    private MainViewModel CreateViewModel(IUiDispatcher? dispatcher = null) =>
        new(_scan, _settings, _dialogs, _export, _launcher, dispatcher ?? InlineDispatcher.Instance);

    private async Task<MainViewModel> ScannedViewModelAsync()
    {
        _scan.Returns(SampleResults());
        var vm = CreateViewModel();
        await vm.ScanAsync();
        return vm;
    }

    // ------------------------------------------------------------ lifecycle

    [Fact]
    public void Starts_idle_without_scanning_or_network()
    {
        var vm = CreateViewModel();

        Assert.Equal(ScanState.Idle, vm.State);
        Assert.Empty(_scan.Calls);
        Assert.Equal("Ready.", vm.StatusPrompt);
        Assert.Equal("Scan System", vm.PrimaryActionLabel);
        Assert.Equal("SCAN", vm.TopActionLabel);
        Assert.True(vm.IsEmptyStateVisible);
        Assert.Equal("No scan data — click [ Scan System ] to inspect installed apps & games.", vm.EmptyStateMessage);
        Assert.False(vm.HasUnknown);
        Assert.False(vm.CanExport);
        Assert.False(vm.IsLogOpen);
    }

    [Fact]
    public async Task Completed_scan_loads_rows_and_updates_prompt()
    {
        var vm = await ScannedViewModelAsync();

        Assert.Equal(ScanState.Completed, vm.State);
        Assert.Equal(10, vm.AllRows.Count);
        Assert.Equal(10, vm.VisibleRows.Count);
        Assert.Equal(3, vm.UnknownCount);
        Assert.Equal("Complete: 10 items — 3 unknown", vm.StatusPrompt);
        Assert.Equal(100, vm.ProgressValue);
        Assert.Equal("Rescan", vm.PrimaryActionLabel);
        Assert.Equal("RESCAN", vm.TopActionLabel);
        Assert.False(vm.IsEmptyStateVisible);
        Assert.Equal("Select all unknown (3)", vm.SelectAllUnknownLabel);
    }

    [Fact]
    public async Task Scanning_state_shows_cancel_and_disables_primary_action()
    {
        var gate = new TaskCompletionSource<IReadOnlyList<CompatibilityResult>>();
        _scan.Does((_, _, _) => gate.Task);
        var vm = CreateViewModel();

        var scan = vm.ScanAsync();

        Assert.Equal(ScanState.Scanning, vm.State);
        Assert.True(vm.IsScanning);
        Assert.Equal("CANCEL", vm.TopActionLabel);
        Assert.Equal("Scanning...", vm.PrimaryActionLabel);
        Assert.False(vm.PrimaryActionCommand.CanExecute(null));
        Assert.False(vm.ScanCommand.CanExecute(null));
        Assert.True(vm.CancelCommand.CanExecute(null));
        Assert.Equal("Scanning installed apps & games...", vm.EmptyStateMessage);

        gate.SetResult(SampleResults());
        await scan;
        Assert.Equal(ScanState.Completed, vm.State);
        Assert.True(vm.PrimaryActionCommand.CanExecute(null));
        Assert.False(vm.CancelCommand.CanExecute(null));
    }

    [Fact]
    public async Task Cancel_moves_to_cancelled_state()
    {
        _scan.Does(async (_, _, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return [];
        });
        var vm = CreateViewModel();

        var scan = vm.ScanAsync();
        vm.TopActionCommand.Execute(null); // CANCEL
        await scan;

        Assert.Equal(ScanState.Cancelled, vm.State);
        Assert.Equal("Scan cancelled.", vm.StatusPrompt);
        Assert.Equal("Scan System", vm.PrimaryActionLabel);
        Assert.Equal("Scan cancelled — click [ Scan System ] to start again.", vm.EmptyStateMessage);
        Assert.Empty(vm.AllRows);
    }

    [Fact]
    public async Task Failure_moves_to_failed_state_and_logs_error_type_only()
    {
        _scan.Does((_, _, _) => Task.FromException<IReadOnlyList<CompatibilityResult>>(new InvalidOperationException(@"C:\Users\jdoe\secret")));
        var vm = CreateViewModel();

        await vm.ScanAsync();

        Assert.Equal(ScanState.Failed, vm.State);
        Assert.Equal("Scan failed — see log.", vm.StatusPrompt);
        var error = Assert.Single(vm.LogEntries, e => e.Category == ScanLogCategory.Error);
        Assert.Equal("Scan failed (InvalidOperationException)", error.Message);
        Assert.DoesNotContain("jdoe", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rescan_clears_previous_rows_and_selection()
    {
        var vm = await ScannedViewModelAsync();
        vm.AreAllUnknownSelected = true;
        _scan.Returns([Result("Only One", CompatibilityStatus.Full)]);

        await vm.ScanAsync();

        Assert.Single(vm.AllRows);
        Assert.Equal(0, vm.SelectedUnknownCount);
        Assert.Equal(0, vm.UnknownCount);
        Assert.False(vm.HasUnknown);
    }

    [Fact]
    public async Task Offline_mode_setting_is_passed_to_the_scan()
    {
        var vm = CreateViewModel();
        await vm.ScanAsync();
        _settings.Update(s => s with { OfflineMode = true });
        await vm.ScanAsync();

        Assert.Equal([false, true], _scan.Calls.Select(o => o.OfflineMode));
    }

    [Fact]
    public async Task Auto_open_log_setting_opens_drawer_when_scan_starts()
    {
        var vm = CreateViewModel();
        await vm.ScanAsync();
        Assert.False(vm.IsLogOpen);

        _settings.Update(s => s with { AutoOpenLogOnScan = true });
        await vm.ScanAsync();
        Assert.True(vm.IsLogOpen);
    }

    // ------------------------------------------------------------ progress & log

    [Fact]
    public async Task Progress_updates_prompt_and_bar_and_ignores_out_of_order_reports()
    {
        var snapshots = new List<(string Prompt, double Progress)>();
        var readouts = new List<(string Text, bool Indeterminate)>();
        _scan.Does((_, progress, _) =>
        {
            var vmRef = _vmUnderTest!;
            progress!.Report(new ScanProgress(ScanPhase.Scanning, 0, 2, "Scanning Windows Registry"));
            snapshots.Add((vmRef.StatusPrompt, vmRef.ProgressValue));
            readouts.Add((vmRef.ProgressText, vmRef.IsProgressIndeterminate));
            progress.Report(new ScanProgress(ScanPhase.Deduplicating, 0, 10, "Merging duplicates"));
            snapshots.Add((vmRef.StatusPrompt, vmRef.ProgressValue));
            readouts.Add((vmRef.ProgressText, vmRef.IsProgressIndeterminate));
            progress.Report(new ScanProgress(ScanPhase.LoadingAntiCheatData, 0, 1, "Loading anti-cheat data"));
            snapshots.Add((vmRef.StatusPrompt, vmRef.ProgressValue));
            readouts.Add((vmRef.ProgressText, vmRef.IsProgressIndeterminate));
            progress.Report(new ScanProgress(ScanPhase.Resolving, 14, 32, "Checked X"));
            snapshots.Add((vmRef.StatusPrompt, vmRef.ProgressValue));
            readouts.Add((vmRef.ProgressText, vmRef.IsProgressIndeterminate));
            progress.Report(new ScanProgress(ScanPhase.Resolving, 13, 32, "Checked Y")); // late, out of order
            snapshots.Add((vmRef.StatusPrompt, vmRef.ProgressValue));
            readouts.Add((vmRef.ProgressText, vmRef.IsProgressIndeterminate));
            progress.Report(new ScanProgress(ScanPhase.Scanning, 1, 2, "Scanning Steam Library")); // earlier phase
            snapshots.Add((vmRef.StatusPrompt, vmRef.ProgressValue));
            readouts.Add((vmRef.ProgressText, vmRef.IsProgressIndeterminate));
            return Task.FromResult(SampleResults());
        });
        var vm = CreateViewModel();
        _vmUnderTest = vm;

        await vm.ScanAsync();

        Assert.Equal("Scanning Windows Registry...", snapshots[0].Prompt);
        Assert.Equal("Merging duplicates...", snapshots[1].Prompt);
        Assert.Equal("Loading anti-cheat data...", snapshots[2].Prompt);
        Assert.Equal("Scanning 14 / 32 items...", snapshots[3].Prompt);
        Assert.Equal(snapshots[3], snapshots[4]);
        Assert.Equal(snapshots[3], snapshots[5]);
        Assert.True(snapshots.Select(s => s.Progress).Zip(snapshots.Skip(1).Select(s => s.Progress)).All(p => p.First <= p.Second));
        Assert.InRange(snapshots[3].Progress, 30, 100);

        // Total unknown while scanners run: indeterminate bar, no readout. Then "14 / 32" next to a determinate bar.
        Assert.Equal(("", true), readouts[0]);
        Assert.Equal(("", true), readouts[1]);
        Assert.Equal(("", true), readouts[2]);
        Assert.Equal(("14 / 32", false), readouts[3]);
        Assert.Equal(("10 / 10", false), (vm.ProgressText, vm.IsProgressIndeterminate));
    }

    private MainViewModel? _vmUnderTest;

    [Fact]
    public async Task Primary_action_is_emphasized_only_when_it_is_the_clear_next_step()
    {
        var gate = new TaskCompletionSource<IReadOnlyList<CompatibilityResult>>();
        _scan.Does((_, _, _) => gate.Task);
        var vm = CreateViewModel();
        Assert.True(vm.IsPrimaryActionEmphasized); // Scan System before the first scan

        var scan = vm.ScanAsync();
        Assert.False(vm.IsPrimaryActionEmphasized); // Scanning...
        Assert.True(vm.IsProgressIndeterminate);

        gate.SetResult(SampleResults());
        await scan;
        Assert.False(vm.IsPrimaryActionEmphasized); // Rescan is secondary
        Assert.False(vm.IsProgressIndeterminate);

        vm.AllRows.First(r => r.IsUnknown).IsSelected = true;
        Assert.True(vm.IsPrimaryActionEmphasized); // Export Unknown (1)

        vm.AreAllUnknownSelected = false;
        Assert.False(vm.IsPrimaryActionEmphasized);
    }

    [Fact]
    public async Task Cancelled_and_failed_scans_reset_progress_and_emphasize_scan_again()
    {
        _scan.Does((_, _, _) => Task.FromException<IReadOnlyList<CompatibilityResult>>(new InvalidOperationException()));
        var vm = CreateViewModel();

        await vm.ScanAsync();

        Assert.Equal(0, vm.ProgressValue);
        Assert.Equal(string.Empty, vm.ProgressText);
        Assert.False(vm.IsProgressIndeterminate);
        Assert.True(vm.IsPrimaryActionEmphasized);
        Assert.Equal("Scan System", vm.PrimaryActionLabel);
    }

    [Fact]
    public async Task Late_progress_after_completion_is_ignored()
    {
        var dispatcher = new QueueDispatcher();
        _scan.Does((_, progress, _) =>
        {
            progress!.Report(new ScanProgress(ScanPhase.Resolving, 5, 10, "Checked"));
            return Task.FromResult(SampleResults());
        });
        var vm = CreateViewModel(dispatcher);

        await vm.ScanAsync();
        dispatcher.Drain();

        Assert.Equal("Complete: 10 items — 3 unknown", vm.StatusPrompt);
        Assert.Equal(100, vm.ProgressValue);
    }

    [Fact]
    public void Collects_log_events_through_the_dispatcher_and_clears()
    {
        var dispatcher = new QueueDispatcher();
        var vm = CreateViewModel(dispatcher);

        _scan.Log.Info("one");
        _scan.Log.Warning("two");
        _scan.Log.Error("three");
        Assert.Empty(vm.LogEntries);

        dispatcher.Drain();
        Assert.Equal(["one", "two", "three"], vm.LogEntries.Select(e => e.Message));
        Assert.Equal([ScanLogCategory.Info, ScanLogCategory.Warning, ScanLogCategory.Error], vm.LogEntries.Select(e => e.Category));
        Assert.All(vm.LogEntries, e => Assert.Matches(@"^\d{2}:\d{2}:\d{2}$", e.TimeText));

        vm.ClearLogCommand.Execute(null);
        Assert.Empty(vm.LogEntries);
    }

    [Fact]
    public void Log_is_capped()
    {
        var vm = CreateViewModel();
        for (var i = 0; i < MainViewModel.MaxLogEntries + 25; i++)
        {
            _scan.Log.Info($"entry {i}");
        }

        Assert.Equal(MainViewModel.MaxLogEntries, vm.LogEntries.Count);
        Assert.Equal($"entry {MainViewModel.MaxLogEntries + 24}", vm.LogEntries[^1].Message);
    }

    [Fact]
    public void Dispose_unsubscribes_from_the_log()
    {
        var vm = CreateViewModel();
        vm.Dispose();
        _scan.Log.Info("after dispose");

        Assert.Empty(vm.LogEntries);
    }

    // ------------------------------------------------------------ filters

    [Theory]
    [InlineData(null, 10)]
    [InlineData(CompatibilityStatus.Full, 3)]
    [InlineData(CompatibilityStatus.Partial, 1)]
    [InlineData(CompatibilityStatus.Bad, 1)]
    [InlineData(CompatibilityStatus.None, 2)]
    [InlineData(CompatibilityStatus.Unknown, 3)]
    public async Task Status_filter_limits_visible_rows(CompatibilityStatus? status, int expected)
    {
        var vm = await ScannedViewModelAsync();
        vm.StatusFilter = status;

        Assert.Equal(expected, vm.VisibleRows.Count);
        Assert.All(vm.VisibleRows, r => Assert.True(status is null || r.Status == status));
    }

    [Fact]
    public async Task Status_filter_tabs_show_live_counts_and_active_state()
    {
        var vm = await ScannedViewModelAsync();

        Assert.Equal(["ALL (10)", "FULL (3)", "PARTIAL (1)", "BAD (1)", "NONE (2)", "UNKNOWN (3)"], vm.StatusFilters.Select(f => f.DisplayText));
        Assert.True(vm.StatusFilters[0].IsActive);

        vm.StatusFilters[5].SelectCommand.Execute(null);

        Assert.Equal(CompatibilityStatus.Unknown, vm.StatusFilter);
        Assert.Equal([false, false, false, false, false, true], vm.StatusFilters.Select(f => f.IsActive));
    }

    [Fact]
    public async Task Type_filter_limits_to_apps_or_games_and_updates_counts()
    {
        var vm = await ScannedViewModelAsync();
        Assert.Equal(["ALL", "APPS", "GAMES"], vm.TypeFilters.Select(f => f.DisplayText));

        vm.TypeFilters[2].SelectCommand.Execute(null);
        Assert.Equal(ItemTypeFilter.Games, vm.TypeFilter);
        Assert.Equal(3, vm.VisibleRows.Count);
        Assert.All(vm.VisibleRows, r => Assert.True(r.IsGame));
        Assert.Equal("ALL (3)", vm.StatusFilters[0].DisplayText);
        Assert.Equal("UNKNOWN (1)", vm.StatusFilters[5].DisplayText);

        vm.TypeFilter = ItemTypeFilter.Apps;
        Assert.Equal(7, vm.VisibleRows.Count);
        Assert.All(vm.VisibleRows, r => Assert.False(r.IsGame));
    }

    [Theory]
    [InlineData("chrome", new[] { "Google Chrome" })]
    [InlineData("ACME", new[] { "Some Obscure Tool", "Another Utility" })]
    [InlineData("  microsoft ", new[] { "Microsoft PowerToys" })]
    [InlineData("zzz-no-match", new string[0])]
    [InlineData("", null)]
    public async Task Search_filters_by_name_and_publisher(string query, string[]? expected)
    {
        var vm = await ScannedViewModelAsync();
        vm.SearchText = query;

        if (expected is null)
        {
            Assert.Equal(10, vm.VisibleRows.Count);
        }
        else
        {
            Assert.Equal(expected.Order(), vm.VisibleRows.Select(r => r.DisplayName).Order());
        }
    }

    [Fact]
    public async Task Filters_combine_and_show_no_match_message()
    {
        var vm = await ScannedViewModelAsync();
        vm.TypeFilter = ItemTypeFilter.Games;
        vm.StatusFilter = CompatibilityStatus.Partial;

        Assert.Empty(vm.VisibleRows);
        Assert.True(vm.IsEmptyStateVisible);
        Assert.Equal("No items match the current filters.", vm.EmptyStateMessage);
    }

    [Fact]
    public async Task Empty_scan_result_shows_nothing_found_message()
    {
        var vm = CreateViewModel();
        await vm.ScanAsync();

        Assert.Equal("No installed apps or games found.", vm.EmptyStateMessage);
        Assert.Equal("Complete: 0 items — 0 unknown", vm.StatusPrompt);
        Assert.False(vm.HasUnknown);
    }

    // ------------------------------------------------------------ selection & primary action

    [Fact]
    public async Task Only_unknown_rows_can_be_selected()
    {
        var vm = await ScannedViewModelAsync();
        var known = vm.AllRows.First(r => !r.IsUnknown);
        var unknown = vm.AllRows.First(r => r.IsUnknown);

        known.IsSelected = true;
        unknown.IsSelected = true;

        Assert.False(known.IsSelected);
        Assert.True(unknown.IsSelected);
        Assert.Equal(1, vm.SelectedUnknownCount);
        Assert.Equal("Export Unknown (1)", vm.PrimaryActionLabel);
        Assert.True(vm.CanExport);
    }

    [Fact]
    public async Task Select_all_unknown_toggles_every_unknown_row()
    {
        var vm = await ScannedViewModelAsync();

        vm.AreAllUnknownSelected = true;
        Assert.Equal(3, vm.SelectedUnknownCount);
        Assert.True(vm.AreAllUnknownSelected);
        Assert.All(vm.AllRows.Where(r => r.IsUnknown), r => Assert.True(r.IsSelected));
        Assert.All(vm.AllRows.Where(r => !r.IsUnknown), r => Assert.False(r.IsSelected));
        Assert.Equal("Export Unknown (3)", vm.PrimaryActionLabel);

        vm.AllRows.First(r => r.IsUnknown).IsSelected = false;
        Assert.False(vm.AreAllUnknownSelected);
        Assert.Equal("Export Unknown (2)", vm.PrimaryActionLabel);

        vm.AreAllUnknownSelected = false;
        Assert.Equal(0, vm.SelectedUnknownCount);
        Assert.Equal("Rescan", vm.PrimaryActionLabel);
    }

    [Fact]
    public async Task Bulk_selection_includes_unknown_rows_hidden_by_filters()
    {
        var vm = await ScannedViewModelAsync();
        vm.TypeFilter = ItemTypeFilter.Games;

        vm.AreAllUnknownSelected = true;

        Assert.Equal(3, vm.SelectedUnknownCount);
    }

    [Fact]
    public async Task Primary_action_scans_when_nothing_is_selected()
    {
        var vm = await ScannedViewModelAsync();
        await vm.PrimaryActionCommand.ExecuteAsync();

        Assert.Equal(2, _scan.Calls.Count);
        Assert.Empty(_export.Exports);
    }

    // ------------------------------------------------------------ export

    [Fact]
    public async Task Primary_action_exports_selected_unknown_items()
    {
        var vm = await ScannedViewModelAsync();
        vm.AreAllUnknownSelected = true;
        _dialogs.SavePath = Path.Combine(_directory, "my-export.json");

        await vm.PrimaryActionCommand.ExecuteAsync();

        Assert.Equal([MainViewModel.DefaultExportFileName], _dialogs.SaveDialogDefaults);
        var (path, items) = Assert.Single(_export.Exports);
        Assert.Equal(_dialogs.SavePath, path);
        Assert.Equal(["Some Obscure Tool", "Another Utility", "Brand New Game"], items.Select(i => i.App.DisplayName));
        Assert.All(items, i => Assert.Equal(CompatibilityStatus.Unknown, i.Status));
        Assert.Equal("Exported 3 unknown entries to JSON.", vm.StatusPrompt);
        Assert.Single(_scan.Calls); // no rescan
    }

    [Fact]
    public async Task Export_logs_count_and_file_name_only()
    {
        var vm = await ScannedViewModelAsync();
        vm.AllRows.First(r => r.IsUnknown).IsSelected = true;
        _dialogs.SavePath = Path.Combine(_directory, "jdoe-private", "unknown-apps.json");

        await vm.ExportAsync();

        var entry = Assert.Single(vm.LogEntries, e => e.Category == ScanLogCategory.Success && e.Message.StartsWith("Exported", StringComparison.Ordinal));
        Assert.Equal("Exported 1 unknown entry to unknown-apps.json", entry.Message);
        Assert.DoesNotContain("jdoe-private", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancelled_save_dialog_exports_nothing()
    {
        var vm = await ScannedViewModelAsync();
        vm.AreAllUnknownSelected = true;
        _dialogs.SavePath = null;

        await vm.ExportAsync();

        Assert.Empty(_export.Exports);
        Assert.Equal("Complete: 10 items — 3 unknown", vm.StatusPrompt);
    }

    [Fact]
    public async Task Export_failure_is_logged_without_crashing()
    {
        var vm = await ScannedViewModelAsync();
        vm.AreAllUnknownSelected = true;
        _dialogs.SavePath = Path.Combine(_directory, "x.json");
        _export.Throw = new UnauthorizedAccessException(@"Access to C:\Users\jdoe denied");

        await vm.ExportAsync();

        Assert.Equal("Export failed — see log.", vm.StatusPrompt);
        var error = Assert.Single(vm.LogEntries, e => e.Category == ScanLogCategory.Error);
        Assert.Equal("Export failed (UnauthorizedAccessException)", error.Message);
    }

    [Fact]
    public async Task Export_with_real_exporter_writes_sanitized_json()
    {
        Directory.CreateDirectory(_directory);
        _scan.Returns(SampleResults());
        var vm = new MainViewModel(_scan, _settings, _dialogs, new UnknownAppExportService(), _launcher, InlineDispatcher.Instance);
        await vm.ScanAsync();
        vm.AreAllUnknownSelected = true;
        _dialogs.SavePath = Path.Combine(_directory, "unknown-apps.json");

        await vm.ExportAsync();

        var json = await File.ReadAllTextAsync(_dialogs.SavePath);
        var entries = Core.Data.AppDatabase.Parse(json);
        Assert.Equal(["another-utility", "brand-new-game", "some-obscure-tool"], entries.Select(e => e.Id));
        Assert.All(entries, e => Assert.Equal(CompatibilityStatus.Unknown, e.Status));
        Assert.DoesNotContain(_directory, json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("999001", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Settings_command_opens_dialog()
    {
        var vm = CreateViewModel();
        vm.OpenSettingsCommand.Execute(null);

        Assert.Equal(1, _dialogs.SettingsShown);
    }
}
