using LinuxCompatChecker.Core.Diagnostics;

namespace LinuxCompatChecker.Core.Scanning.Registry;

/// <summary>
/// Lists installed applications from the Windows Uninstall registry keys (read-only) and filters out system noise.
/// </summary>
public sealed class WindowsRegistryScanner : IAppScanner
{
    /// <summary>Uninstall keys read by the scanner.</summary>
    public static IReadOnlyList<(RegistryRoot Root, string Path)> UninstallKeys { get; } =
    [
        (RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
        (RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
        (RegistryRoot.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
    ];

    // Only these values are ever read; install locations and uninstall strings are deliberately excluded.
    private static readonly string[] ValueNames =
        ["DisplayName", "Publisher", "DisplayVersion", "SystemComponent", "ParentKeyName", "ReleaseType"];

    private readonly IRegistryReader _registry;
    private readonly ScanLog? _log;

    /// <summary>Creates the scanner.</summary>
    public WindowsRegistryScanner(IRegistryReader registry, ScanLog? log = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _log = log;
    }

    /// <inheritdoc />
    public string Name => "Windows Registry";

    /// <inheritdoc />
    public Task<IReadOnlyList<ScannedApp>> ScanAsync(CancellationToken cancellationToken) =>
        Task.Run(() => Scan(cancellationToken), cancellationToken);

    /// <summary>Reads one Uninstall sub-key into a filterable entry.</summary>
    public static RegistryUninstallEntry ReadEntry(IRegistryReader registry, RegistryRoot root, string uninstallPath, string keyName)
    {
        ArgumentNullException.ThrowIfNull(registry);
        var values = registry.GetValues(root, uninstallPath + "\\" + keyName, ValueNames);

        return new RegistryUninstallEntry
        {
            KeyName = keyName,
            DisplayName = AsString(values, "DisplayName"),
            Publisher = AsString(values, "Publisher"),
            DisplayVersion = AsString(values, "DisplayVersion"),
            SystemComponent = AsInt(values, "SystemComponent") == 1,
            ParentKeyName = AsString(values, "ParentKeyName"),
            ReleaseType = AsString(values, "ReleaseType"),
        };
    }

    private IReadOnlyList<ScannedApp> Scan(CancellationToken cancellationToken)
    {
        var results = new List<ScannedApp>();
        var filtered = 0;
        var unreadable = 0;

        foreach (var (root, path) in UninstallKeys)
        {
            IReadOnlyList<string> keyNames;
            try
            {
                keyNames = _registry.GetSubKeyNames(root, path);
            }
            catch (Exception ex) when (RegistryAccess.IsAccessFailure(ex))
            {
                unreadable++;
                continue;
            }

            foreach (var keyName in keyNames)
            {
                cancellationToken.ThrowIfCancellationRequested();

                RegistryUninstallEntry entry;
                try
                {
                    entry = ReadEntry(_registry, root, path, keyName);
                }
                catch (Exception ex) when (RegistryAccess.IsAccessFailure(ex))
                {
                    unreadable++; // skip only this entry
                    continue;
                }

                if (RegistryNoiseFilter.IsNoise(entry))
                {
                    filtered++;
                    continue;
                }

                results.Add(new ScannedApp
                {
                    DisplayName = entry.DisplayName!.Trim(),
                    Publisher = entry.Publisher?.Trim(),
                    Version = entry.DisplayVersion?.Trim(),
                    Type = AppItemType.Application,
                    Source = ScanSource.WindowsRegistry,
                });
            }
        }

        _log?.Info($"Windows Registry: {results.Count} application(s) found, {filtered} system/runtime entr{(filtered == 1 ? "y" : "ies")} filtered");
        if (unreadable > 0)
        {
            // Only a count is logged: key names can identify the machine or user.
            _log?.Warning($"Windows Registry: {unreadable} unreadable entr{(unreadable == 1 ? "y" : "ies")} skipped (access denied or corrupted)");
        }

        return results;
    }

    private static string? AsString(IReadOnlyDictionary<string, object> values, string name) =>
        values.TryGetValue(name, out var value) && value is string s && !string.IsNullOrWhiteSpace(s) ? s : null;

    private static int? AsInt(IReadOnlyDictionary<string, object> values, string name) =>
        values.TryGetValue(name, out var value)
            ? value switch
            {
                int i => i,
                long l => (int)l,
                string s when int.TryParse(s, out var parsed) => parsed,
                _ => null,
            }
            : null;
}
