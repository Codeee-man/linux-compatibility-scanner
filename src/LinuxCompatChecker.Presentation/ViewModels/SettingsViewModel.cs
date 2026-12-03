using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Theming;
using LinuxCompatChecker.Presentation.Mvvm;
using LinuxCompatChecker.Presentation.Services;

namespace LinuxCompatChecker.Presentation.ViewModels;

/// <summary>
/// View model of the compact <c>[ SETTINGS ]</c> dialog: accent picker, font picker and two toggles. Every change
/// goes through <see cref="SettingsService.Update"/>, which persists to local JSON and triggers the live redraw.
/// </summary>
public sealed class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly SettingsService _settings;

    /// <summary>Creates the view model.</summary>
    public SettingsViewModel(SettingsService settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));

        AccentOptions = ThemePalette.AccentPresets
            .Select(preset => new PresetOptionViewModel(
                preset,
                ThemePalette.GetDisplayName(preset).ToUpperInvariant(),
                null,
                ThemePalette.GetAccentHex(preset),
                () => SelectAccent(preset)))
            .ToList();

        FontOptions = ThemePalette.FontPresets
            .Select(preset => new PresetOptionViewModel(
                preset,
                ThemePalette.GetDisplayName(preset).ToUpperInvariant(),
                FontDescription(preset),
                null,
                () => SelectFont(preset)))
            .ToList();

        _settings.SettingsChanged += OnSettingsChanged;
        Refresh(_settings.Current);
    }

    /// <summary>The 5 accent presets.</summary>
    public IReadOnlyList<PresetOptionViewModel> AccentOptions { get; }

    /// <summary>The 3 font presets.</summary>
    public IReadOnlyList<PresetOptionViewModel> FontOptions { get; }

    /// <summary>Local database only; skip ProtonDB and anti-cheat lookups.</summary>
    public bool OfflineMode
    {
        get => _settings.Current.OfflineMode;
        set
        {
            if (value != _settings.Current.OfflineMode)
            {
                _settings.Update(s => s with { OfflineMode = value });
            }
        }
    }

    /// <summary>Open the LOG drawer automatically when a scan starts.</summary>
    public bool AutoOpenLogOnScan
    {
        get => _settings.Current.AutoOpenLogOnScan;
        set
        {
            if (value != _settings.Current.AutoOpenLogOnScan)
            {
                _settings.Update(s => s with { AutoOpenLogOnScan = value });
            }
        }
    }

    /// <summary>Applies an accent preset (persisted, instant redraw).</summary>
    public void SelectAccent(AccentPreset preset)
    {
        if (preset != _settings.Current.AccentPreset)
        {
            _settings.Update(s => s with { AccentPreset = preset });
        }
    }

    /// <summary>Applies a font preset (persisted, instant redraw).</summary>
    public void SelectFont(FontPreset preset)
    {
        if (preset != _settings.Current.FontPreset)
        {
            _settings.Update(s => s with { FontPreset = preset });
        }
    }

    /// <inheritdoc />
    public void Dispose() => _settings.SettingsChanged -= OnSettingsChanged;

    private void OnSettingsChanged(object? sender, AppSettings settings) => Refresh(settings);

    private void Refresh(AppSettings settings)
    {
        foreach (var option in AccentOptions)
        {
            option.IsSelected = (AccentPreset)option.Value == settings.AccentPreset;
        }

        foreach (var option in FontOptions)
        {
            option.IsSelected = (FontPreset)option.Value == settings.FontPreset;
        }

        OnPropertyChanged(nameof(OfflineMode));
        OnPropertyChanged(nameof(AutoOpenLogOnScan));
    }

    private static string FontDescription(FontPreset preset) => preset switch
    {
        FontPreset.VT323 => "BUNDLED TERMINAL FONT",
        FontPreset.Mono => "CONSOLAS / MONOSPACE",
        FontPreset.Sans => "SEGOE UI",
        _ => string.Empty,
    };
}
