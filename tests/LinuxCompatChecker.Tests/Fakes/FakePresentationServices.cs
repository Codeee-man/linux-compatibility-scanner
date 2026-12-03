using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Presentation.Services;

namespace LinuxCompatChecker.Tests.Fakes;

/// <summary>Scan service whose behavior is scripted per test.</summary>
internal sealed class FakeScanService : IScanService
{
    private Func<ScanOptions, IProgress<ScanProgress>?, CancellationToken, Task<IReadOnlyList<CompatibilityResult>>> _scan;

    public FakeScanService(IReadOnlyList<CompatibilityResult>? results = null)
    {
        _scan = (_, _, _) => Task.FromResult(results ?? []);
    }

    public ScanLog Log { get; } = new();

    public List<ScanOptions> Calls { get; } = [];

    public FakeScanService Returns(IReadOnlyList<CompatibilityResult> results)
    {
        _scan = (_, _, _) => Task.FromResult(results);
        return this;
    }

    public FakeScanService Does(Func<ScanOptions, IProgress<ScanProgress>?, CancellationToken, Task<IReadOnlyList<CompatibilityResult>>> scan)
    {
        _scan = scan;
        return this;
    }

    public Task<IReadOnlyList<CompatibilityResult>> ScanAsync(ScanOptions options, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        Calls.Add(options);
        return _scan(options, progress, cancellationToken);
    }
}

internal sealed class FakeDialogService : IDialogService
{
    public string? SavePath { get; set; }

    public List<string> SaveDialogDefaults { get; } = [];

    public int SettingsShown { get; private set; }

    public string? ShowSaveJsonDialog(string defaultFileName)
    {
        SaveDialogDefaults.Add(defaultFileName);
        return SavePath;
    }

    public void ShowSettings() => SettingsShown++;
}

internal sealed class RecordingExportService : IExportService
{
    public List<(string Path, IReadOnlyList<CompatibilityResult> Items)> Exports { get; } = [];

    public Exception? Throw { get; set; }

    public Task<int> ExportAsync(string filePath, IReadOnlyList<CompatibilityResult> items, CancellationToken cancellationToken)
    {
        if (Throw is not null)
        {
            return Task.FromException<int>(Throw);
        }

        Exports.Add((filePath, items));
        return Task.FromResult(items.Count);
    }
}

internal sealed class RecordingUrlLauncher : IUrlLauncher
{
    public List<string> Opened { get; } = [];

    public bool TryOpen(string? url)
    {
        if (!SafeUrl.TryCreate(url, out var uri))
        {
            return false;
        }

        Opened.Add(uri.AbsoluteUri);
        return true;
    }
}

/// <summary>Queues posted actions so tests can simulate late UI-thread delivery.</summary>
internal sealed class QueueDispatcher : IUiDispatcher
{
    private readonly Queue<Action> _queue = new();

    public int Pending => _queue.Count;

    public void Post(Action action) => _queue.Enqueue(action);

    public void Drain()
    {
        while (_queue.Count > 0)
        {
            _queue.Dequeue()();
        }
    }
}
