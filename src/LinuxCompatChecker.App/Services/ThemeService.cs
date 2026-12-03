using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Presentation.Services;
using LinuxCompatChecker.Presentation.Theming;

namespace LinuxCompatChecker.App.Services;

/// <summary>
/// Central theme module. Converts <see cref="ThemeResourcePlan"/> values (palette, user accent, semantic status and
/// log colors, fonts and sizes) into frozen WPF resources in a <see cref="ResourceDictionary"/> (normally
/// <c>Application.Resources</c>). Every window, dialog and control binds to these keys via <c>DynamicResource</c>;
/// replacing the values redraws the whole UI live when <see cref="SettingsService.SettingsChanged"/> fires.
/// </summary>
public sealed class ThemeService : IDisposable
{
    private static readonly Uri FontBaseUri = new("pack://application:,,,/");
    private const string BundledVt323 = "./Assets/Fonts/#VT323";

    private readonly ResourceDictionary _resources;
    private readonly SettingsService _settings;
    private readonly Dispatcher _dispatcher;

    /// <summary>Creates the service, applies the current settings and subscribes to changes.</summary>
    public ThemeService(ResourceDictionary resources, SettingsService settings)
    {
        _resources = resources ?? throw new ArgumentNullException(nameof(resources));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _dispatcher = Dispatcher.CurrentDispatcher;

        Apply(_settings.Current);
        _settings.SettingsChanged += OnSettingsChanged;
    }

    /// <summary>Accent preset currently applied.</summary>
    public AccentPreset ActiveAccent { get; private set; }

    /// <summary>Font preset currently applied.</summary>
    public FontPreset ActiveFont { get; private set; }

    /// <summary>Replaces all theme resources for <paramref name="settings"/>. Marshals to the UI thread.</summary>
    public void Apply(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.Invoke(() => Apply(settings));
            return;
        }

        foreach (var (key, value) in ThemeResourcePlan.Build(settings))
        {
            _resources[key] = value switch
            {
                ColorResource color => CreateBrush(color.Hex),
                FontResource font => CreateFontFamily(font),
                SizeResource size => size.Value,
                _ => throw new InvalidOperationException($"Unsupported theme resource '{key}'."),
            };
        }

        ActiveAccent = settings.AccentPreset;
        ActiveFont = settings.FontPreset;
    }

    /// <summary>Converts a font resource. VT323 loads from the embedded resource first, with system fallbacks.</summary>
    public static FontFamily CreateFontFamily(FontResource font)
    {
        ArgumentNullException.ThrowIfNull(font);
        return font.UseBundledVt323
            ? new FontFamily(FontBaseUri, $"{BundledVt323}, {font.FallbackStack}")
            : new FontFamily(font.FallbackStack);
    }

    /// <inheritdoc />
    public void Dispose() => _settings.SettingsChanged -= OnSettingsChanged;

    private void OnSettingsChanged(object? sender, AppSettings settings) => Apply(settings);

    private static SolidColorBrush CreateBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
