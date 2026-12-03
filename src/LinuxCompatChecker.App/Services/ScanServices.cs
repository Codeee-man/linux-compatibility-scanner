using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Compatibility.External;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.IO;
using LinuxCompatChecker.Core.Scanning;
using LinuxCompatChecker.Core.Scanning.Epic;
using LinuxCompatChecker.Core.Scanning.Gog;
using LinuxCompatChecker.Core.Scanning.Registry;
using LinuxCompatChecker.Core.Scanning.Steam;
using LinuxCompatChecker.Presentation.Services;

namespace LinuxCompatChecker.App.Services;

/// <summary>
/// Composition root for the read-only scan pipeline. Creating it performs no I/O and no network access; the
/// community database is loaded and online sources (ProtonDB, AreWeAntiCheatYet, GOG catalog, Flathub AppStream) are
/// contacted only when the user starts a scan with offline mode off.
/// </summary>
public sealed class ScanServices : IScanService, IDisposable
{
    private readonly ProtonDbClient _protonDb;
    private readonly AntiCheatClient _antiCheat;
    private readonly GogCatalogClient _gogCatalog;
    private readonly FlathubAppStreamClient _flathub;
    private readonly Lazy<ScanOrchestrator> _orchestrator;

    /// <summary>Creates the scan services.</summary>
    public ScanServices()
    {
        Log = new ScanLog();
        _protonDb = new ProtonDbClient();
        _antiCheat = new AntiCheatClient();
        _gogCatalog = new GogCatalogClient();
        _flathub = new FlathubAppStreamClient();
        _orchestrator = new Lazy<ScanOrchestrator>(CreateOrchestrator, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <inheritdoc />
    public ScanLog Log { get; }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CompatibilityResult>> ScanAsync(ScanOptions options, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        // Registry reads, file parsing and database loading run off the UI thread.
        var orchestrator = await Task.Run(() => _orchestrator.Value, cancellationToken).ConfigureAwait(false);
        return await Task.Run(() => orchestrator.RunAsync(options, progress, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _protonDb.Dispose();
        _antiCheat.Dispose();
        _gogCatalog.Dispose();
        _flathub.Dispose();
    }

    private ScanOrchestrator CreateOrchestrator()
    {
        var registry = new WindowsRegistryReader();
        IAppScanner[] scanners =
        [
            new WindowsRegistryScanner(registry, Log),
            new SteamLibraryScanner(registry, PhysicalFileSystem.Instance, Log),
            new GogLibraryScanner(registry, Log),
            new EpicGamesScanner(registry, PhysicalFileSystem.Instance, Log),
        ];

        return new ScanOrchestrator(
            scanners,
            LocalAppDatabaseResolver.LoadDefault(log: Log),
            _protonDb,
            _antiCheat,
            Log,
            _gogCatalog,
            [_flathub]);
    }
}
