using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Theming;
using LinuxCompatChecker.Presentation.Services;
using LinuxCompatChecker.Presentation.ViewModels;

namespace LinuxCompatChecker.Tests.Presentation;

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "lcc-settings-vm-" + Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(_directory, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Lists_five_accents_with_swatches_and_three_fonts()
    {
        using var vm = new SettingsViewModel(new SettingsService(SettingsPath));

        Assert.Equal(["MATRIX GREEN", "VIVID ORANGE", "CYAN", "AMBER", "SILVER"], vm.AccentOptions.Select(o => o.Label));
        Assert.Equal(["#00FF66", "#FF6B1A", "#00E5FF", "#FFB000", "#E4E8EF"], vm.AccentOptions.Select(o => o.SwatchHex));
        Assert.Equal(["VT323", "MONO", "SANS"], vm.FontOptions.Select(o => o.Label));
        Assert.All(vm.FontOptions, o => Assert.Null(o.SwatchHex));
    }

    [Fact]
    public void Defaults_are_selected_initially()
    {
        using var vm = new SettingsViewModel(new SettingsService(SettingsPath));

        Assert.Equal("MATRIX GREEN", Assert.Single(vm.AccentOptions, o => o.IsSelected).Label);
        Assert.Equal("VT323", Assert.Single(vm.FontOptions, o => o.IsSelected).Label);
        Assert.False(vm.OfflineMode);
        Assert.False(vm.AutoOpenLogOnScan);
    }

    [Theory]
    [InlineData(1, AccentPreset.VividOrange)]
    [InlineData(2, AccentPreset.Cyan)]
    [InlineData(3, AccentPreset.Amber)]
    [InlineData(4, AccentPreset.Silver)]
    public void Selecting_an_accent_applies_live_and_persists(int index, AccentPreset expected)
    {
        var settings = new SettingsService(SettingsPath);
        var changes = new List<AppSettings>();
        settings.SettingsChanged += (_, s) => changes.Add(s);
        using var vm = new SettingsViewModel(settings);

        vm.AccentOptions[index].SelectCommand.Execute(null);

        Assert.Equal(expected, settings.Current.AccentPreset);
        Assert.Equal(expected, Assert.Single(changes).AccentPreset); // live redraw signal for ThemeService
        Assert.Same(vm.AccentOptions[index], Assert.Single(vm.AccentOptions, o => o.IsSelected));
        Assert.Equal(expected, new SettingsService(SettingsPath).Load().AccentPreset);
    }

    [Theory]
    [InlineData(1, FontPreset.Mono)]
    [InlineData(2, FontPreset.Sans)]
    public void Selecting_a_font_applies_live_and_persists(int index, FontPreset expected)
    {
        var settings = new SettingsService(SettingsPath);
        using var vm = new SettingsViewModel(settings);

        vm.FontOptions[index].SelectCommand.Execute(null);

        Assert.Equal(expected, settings.Current.FontPreset);
        Assert.Same(vm.FontOptions[index], Assert.Single(vm.FontOptions, o => o.IsSelected));
        Assert.Equal(expected, new SettingsService(SettingsPath).Load().FontPreset);
    }

    [Fact]
    public void Selecting_the_active_preset_does_not_rewrite_settings()
    {
        var settings = new SettingsService(SettingsPath);
        var changes = 0;
        settings.SettingsChanged += (_, _) => changes++;
        using var vm = new SettingsViewModel(settings);

        vm.AccentOptions[0].SelectCommand.Execute(null);
        vm.FontOptions[0].SelectCommand.Execute(null);

        Assert.Equal(0, changes);
        Assert.False(File.Exists(SettingsPath));
    }

    [Fact]
    public void Toggles_persist_round_trip()
    {
        var settings = new SettingsService(SettingsPath);
        using var vm = new SettingsViewModel(settings);

        vm.OfflineMode = true;
        vm.AutoOpenLogOnScan = true;

        var reloaded = new SettingsService(SettingsPath).Load();
        Assert.True(reloaded.OfflineMode);
        Assert.True(reloaded.AutoOpenLogOnScan);

        vm.OfflineMode = false;
        Assert.False(new SettingsService(SettingsPath).Load().OfflineMode);
    }

    [Fact]
    public void Reflects_changes_made_elsewhere_and_raises_property_changed()
    {
        var settings = new SettingsService(SettingsPath);
        using var vm = new SettingsViewModel(settings);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        settings.Update(s => s with { AccentPreset = AccentPreset.Amber, OfflineMode = true });

        Assert.Equal("AMBER", Assert.Single(vm.AccentOptions, o => o.IsSelected).Label);
        Assert.True(vm.OfflineMode);
        Assert.Contains(nameof(SettingsViewModel.OfflineMode), raised);
    }

    [Fact]
    public void Dispose_stops_listening()
    {
        var settings = new SettingsService(SettingsPath);
        var vm = new SettingsViewModel(settings);
        vm.Dispose();

        settings.Update(s => s with { AccentPreset = AccentPreset.Cyan });

        Assert.Equal("MATRIX GREEN", Assert.Single(vm.AccentOptions, o => o.IsSelected).Label);
    }

    [Fact]
    public void Swatches_come_from_the_theme_palette()
    {
        using var vm = new SettingsViewModel(new SettingsService(SettingsPath));
        Assert.All(vm.AccentOptions, o => Assert.Equal(ThemePalette.GetAccentHex((AccentPreset)o.Value), o.SwatchHex));
    }
}
