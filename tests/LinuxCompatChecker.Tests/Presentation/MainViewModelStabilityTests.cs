using System.Collections.Concurrent;
using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Presentation.Services;
using LinuxCompatChecker.Presentation.ViewModels;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Presentation;

/// <summary>Off-UI-thread scanning, progress throttling and the global error status.</summary>
public sealed class MainViewModelStabilityTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "lcc-vm-stability-" + Guid.NewGuid().ToString("N"));
    private readonly SettingsService _settings;

    public MainViewModelStabilityTests()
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

    private MainViewModel Create(FakeScanService scan, IUiDispatcher dispatcher, TimeProvider? time = null) =>
        new(scan, _settings, new FakeDialogService(), new RecordingExportService(), new RecordingUrlLauncher(), dispatcher, time);

    // ------------------------------------------------------------ UI thread

    [Fact]
    public void Synchronously_blocking_scan_runs_off_the_ui_thread_without_deadlock()
    {
        using var release = new ManualResetEventSlim();
        var scanThread = 0;
        var scan = new FakeScanService().Does((_, progress, _) =>
        {
            scanThread = Environment.CurrentManagedThreadId;
            progress?.Report(new ScanProgress(ScanPhase.Scanning, 0, 1, "Scanning Windows Registry"));

            // A badly behaved source that blocks synchronously. It is only released by work posted to the UI thread,
            // so this completes only if the UI thread stays free while the scan runs.
            if (!release.Wait(TimeSpan.FromSeconds(5)))
            {
                throw new TimeoutException("UI thread was blocked by the scan");
            }

            return Task.FromResult(MainViewModelTests.SampleResults());
        });

        var propertyThreads = new ConcurrentBag<int>();
        var uiThread = 0;
        MainViewModel? vm = null;
        ScanState stateWhileScanning = default;

        SingleThreadSynchronizationContext.Run(async context =>
        {
            uiThread = Environment.CurrentManagedThreadId;
            vm = Create(scan, new SynchronizationContextDispatcher(context));
            vm.PropertyChanged += (_, _) => propertyThreads.Add(Environment.CurrentManagedThreadId);

            var task = vm.ScanAsync();
            stateWhileScanning = vm.State; // ScanAsync returned while the scan is still blocked
            context.Post(_ => release.Set(), null);
            await task;
        }, TimeSpan.FromSeconds(15));

        Assert.Equal(ScanState.Scanning, stateWhileScanning);
        Assert.NotEqual(uiThread, scanThread);
        Assert.Equal(ScanState.Completed, vm!.State);
        Assert.Equal("Complete: 10 items — 3 unknown", vm.StatusPrompt);
        Assert.NotEmpty(propertyThreads);
        Assert.All(propertyThreads, id => Assert.Equal(uiThread, id)); // bound state only changes on the UI thread
    }

    [Fact]
    public void Failing_scan_reports_a_clean_error_on_the_ui_thread()
    {
        var scan = new FakeScanService().Does((_, _, _) => throw new InvalidOperationException(@"C:\Users\jdoe\secret"));
        MainViewModel? vm = null;

        SingleThreadSynchronizationContext.Run(async context =>
        {
            vm = Create(scan, new SynchronizationContextDispatcher(context));
            await vm.ScanAsync();
        }, TimeSpan.FromSeconds(15));

        Assert.Equal(ScanState.Failed, vm!.State);
        Assert.Equal("Scan failed — see log.", vm.StatusPrompt);
        Assert.Contains(vm.LogEntries, e => e.Message == "Scan failed (InvalidOperationException)");
        Assert.DoesNotContain(vm.LogEntries, e => e.Message.Contains("jdoe", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------ throttling

    [Fact]
    public async Task Progress_redraws_are_throttled_but_phase_changes_and_phase_ends_always_flush()
    {
        var time = new ManualTimeProvider();
        var seen = new List<string>();
        MainViewModel? vm = null;

        var scan = new FakeScanService().Does((_, progress, _) =>
        {
            void Report(ScanPhase phase, int completed, int total, TimeSpan advance = default)
            {
                time.Advance(advance);
                progress!.Report(new ScanProgress(phase, completed, total, phase.ToString()));
                seen.Add($"{vm!.StatusPrompt}|{vm.ProgressText}");
            }

            Report(ScanPhase.Scanning, 0, 2);                                  // 0: first report → shown
            Report(ScanPhase.LoadingAntiCheatData, 0, 1);                      // 1: phase change → shown
            Report(ScanPhase.Resolving, 0, 100);                               // 2: phase change → shown
            Report(ScanPhase.Resolving, 1, 100);                               // 3: throttled
            Report(ScanPhase.Resolving, 2, 100, TimeSpan.FromMilliseconds(50)); // 4: throttled (50 ms)
            Report(ScanPhase.Resolving, 3, 100, TimeSpan.FromMilliseconds(40)); // 5: 90 ms ≥ 80 ms → shown
            Report(ScanPhase.Resolving, 4, 100);                               // 6: throttled
            Report(ScanPhase.Resolving, 100, 100);                             // 7: phase end → always shown
            return Task.FromResult(MainViewModelTests.SampleResults());
        });

        vm = Create(scan, InlineDispatcher.Instance, time);
        await vm.ScanAsync();

        Assert.Equal(
        [
            "Scanning...|",
            "Loading anti-cheat data...|",
            "Scanning 0 / 100 items...|0 / 100",
            "Scanning 0 / 100 items...|0 / 100",
            "Scanning 0 / 100 items...|0 / 100",
            "Scanning 3 / 100 items...|3 / 100",
            "Scanning 3 / 100 items...|3 / 100",
            "Scanning 100 / 100 items...|100 / 100",
        ], seen);
        Assert.Equal("Complete: 10 items — 3 unknown", vm.StatusPrompt); // completion always wins
        Assert.Equal(100, vm.ProgressValue);
    }

    [Fact]
    public void Throttle_interval_is_between_75_and_100_ms()
    {
        Assert.InRange(MainViewModel.ProgressThrottle, TimeSpan.FromMilliseconds(75), TimeSpan.FromMilliseconds(100));
    }

    // ------------------------------------------------------------ global error status

    [Fact]
    public void Unexpected_errors_show_a_clean_status_and_log_only_the_type_name()
    {
        var dispatcher = new QueueDispatcher();
        var vm = Create(new FakeScanService(), dispatcher);

        vm.ReportUnexpectedError(new NullReferenceException(@"Object at C:\Users\jdoe\AppData was null"));
        Assert.Equal("Ready.", vm.StatusPrompt); // marshalled to the UI thread, not applied inline

        dispatcher.Drain();

        Assert.Equal("Unexpected error — details saved to crash.log.", vm.StatusPrompt);
        var entry = Assert.Single(vm.LogEntries);
        Assert.Equal("Unexpected error (NullReferenceException); details saved to crash.log", entry.Message);
        Assert.Equal(Core.Diagnostics.ScanLogCategory.Error, entry.Category);
    }

    // ------------------------------------------------------------ helpers

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class SynchronizationContextDispatcher(SynchronizationContext context) : IUiDispatcher
    {
        public void Post(Action action) => context.Post(_ => action(), null);
    }

    /// <summary>A WPF-like UI thread: one dedicated thread pumping a single-threaded synchronization context.</summary>
    private sealed class SingleThreadSynchronizationContext : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();

        public static void Run(Func<SingleThreadSynchronizationContext, Task> body, TimeSpan timeout)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                var context = new SingleThreadSynchronizationContext();
                SetSynchronizationContext(context);
                try
                {
                    var task = body(context);
                    task.ContinueWith(_ => context._queue.CompleteAdding(), TaskScheduler.Default);
                    foreach (var (callback, state) in context._queue.GetConsumingEnumerable())
                    {
                        callback(state);
                    }

                    task.GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            })
            {
                IsBackground = true,
                Name = "Test UI thread",
            };

            thread.Start();
            Assert.True(thread.Join(timeout), "Deadlock: the UI thread did not finish.");
            if (failure is not null)
            {
                throw new InvalidOperationException("UI thread failed", failure);
            }
        }
    }
}
