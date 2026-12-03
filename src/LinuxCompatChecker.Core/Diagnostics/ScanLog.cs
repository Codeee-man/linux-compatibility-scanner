namespace LinuxCompatChecker.Core.Diagnostics;

/// <summary>
/// Thread-safe in-memory log sink shared by scanners, online clients and the orchestrator.
/// Subscribers (the future LOG drawer, tests) receive every <see cref="ScanLogEvent"/> via <see cref="EventLogged"/>.
/// </summary>
public sealed class ScanLog
{
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates a log using <paramref name="timeProvider"/> (defaults to the system clock) for local timestamps.</summary>
    public ScanLog(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Raised for every event, on the thread that wrote it.</summary>
    public event EventHandler<ScanLogEvent>? EventLogged;

    /// <summary>Records an event.</summary>
    public ScanLogEvent Write(ScanLogCategory category, string message)
    {
        var entry = new ScanLogEvent(_timeProvider.GetLocalNow(), category, message);
        EventLogged?.Invoke(this, entry);
        return entry;
    }

    /// <summary>Records an <see cref="ScanLogCategory.Info"/> event.</summary>
    public void Info(string message) => Write(ScanLogCategory.Info, message);

    /// <summary>Records a <see cref="ScanLogCategory.Success"/> event.</summary>
    public void Success(string message) => Write(ScanLogCategory.Success, message);

    /// <summary>Records a <see cref="ScanLogCategory.Warning"/> event.</summary>
    public void Warning(string message) => Write(ScanLogCategory.Warning, message);

    /// <summary>Records an <see cref="ScanLogCategory.Error"/> event.</summary>
    public void Error(string message) => Write(ScanLogCategory.Error, message);
}
