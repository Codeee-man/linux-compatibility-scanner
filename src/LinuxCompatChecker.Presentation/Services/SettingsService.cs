using System.Text.Json;
using LinuxCompatChecker.Core.Data;
using LinuxCompatChecker.Core.Models;

namespace LinuxCompatChecker.Presentation.Services;

/// <summary>
/// Loads and saves local UI preferences (<see cref="AppSettings"/>) as JSON on this machine only.
/// <para>
/// WPF-free so it can be unit-tested on any OS. UI updates happen in the App's ThemeService, which listens to
/// <see cref="SettingsChanged"/>.
/// </para>
/// </summary>
public sealed class SettingsService
{
    /// <summary>File name of the local settings file.</summary>
    public const string SettingsFileName = "settings.json";

    private readonly object _gate = new();

    /// <summary>Creates a service backed by <paramref name="settingsFilePath"/> or <see cref="DefaultSettingsFilePath"/>.</summary>
    public SettingsService(string? settingsFilePath = null)
    {
        SettingsFilePath = settingsFilePath ?? DefaultSettingsFilePath;
    }

    /// <summary><c>%APPDATA%\LinuxCompatChecker\settings.json</c>. Local only; never transmitted or exported.</summary>
    public static string DefaultSettingsFilePath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "LinuxCompatChecker",
            SettingsFileName);

    /// <summary>Absolute path of the backing JSON file.</summary>
    public string SettingsFilePath { get; }

    /// <summary>Current in-memory settings. Starts as <see cref="AppSettings.Default"/> until <see cref="Load"/> is called.</summary>
    public AppSettings Current { get; private set; } = AppSettings.Default;

    /// <summary>Raised after <see cref="Current"/> changes. May be raised on any thread.</summary>
    public event EventHandler<AppSettings>? SettingsChanged;

    /// <summary>
    /// Loads settings from disk. Missing, unreadable, corrupt or out-of-range files fall back to defaults
    /// (the file is left untouched so a user can inspect it).
    /// </summary>
    public AppSettings Load()
    {
        var loaded = ReadFromDisk() ?? AppSettings.Default;
        SetCurrent(loaded);
        return loaded;
    }

    /// <summary>Applies <paramref name="update"/> to <see cref="Current"/>, persists it and raises <see cref="SettingsChanged"/>.</summary>
    /// <returns><see langword="true"/> if the settings were written to disk.</returns>
    public bool Update(Func<AppSettings, AppSettings> update)
    {
        ArgumentNullException.ThrowIfNull(update);

        AppSettings next;
        lock (_gate)
        {
            next = update(Current) ?? throw new InvalidOperationException("Settings update returned null.");
            if (!next.IsValid)
            {
                throw new ArgumentException("Settings contain undefined preset values.", nameof(update));
            }
        }

        SetCurrent(next);
        return Save();
    }

    /// <summary>Writes <see cref="Current"/> to disk atomically.</summary>
    /// <returns><see langword="true"/> on success; <see langword="false"/> if the file could not be written.</returns>
    public bool Save()
    {
        AppSettings snapshot;
        lock (_gate)
        {
            snapshot = Current;
        }

        try
        {
            var directory = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = SettingsFilePath + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(snapshot, CompatJson.Options));
            File.Move(tempPath, SettingsFilePath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private AppSettings? ReadFromDisk()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                return null;
            }

            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsFilePath), CompatJson.Options);
            return settings is { IsValid: true } ? settings : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private void SetCurrent(AppSettings settings)
    {
        bool changed;
        lock (_gate)
        {
            changed = settings != Current;
            Current = settings;
        }

        if (changed)
        {
            SettingsChanged?.Invoke(this, settings);
        }
    }
}
