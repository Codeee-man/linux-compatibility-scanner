using System.Text.Json.Nodes;
using LinuxCompatChecker.Presentation.Services;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Theming;

namespace LinuxCompatChecker.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "lcc-tests-" + Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(_directory, "nested", SettingsService.SettingsFileName);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Defaults_are_matrix_green_and_vt323()
    {
        var defaults = AppSettings.Default;

        Assert.Equal(AccentPreset.MatrixGreen, defaults.AccentPreset);
        Assert.Equal(FontPreset.VT323, defaults.FontPreset);
        Assert.Equal("Matrix Green", ThemePalette.GetDisplayName(defaults.AccentPreset));
        Assert.Equal("VT323", ThemePalette.GetDisplayName(defaults.FontPreset));
        Assert.Equal("#00FF66", ThemePalette.GetAccentHex(defaults.AccentPreset));
    }

    [Fact]
    public void Offline_mode_and_auto_open_log_default_to_false()
    {
        Assert.False(AppSettings.Default.OfflineMode);
        Assert.False(AppSettings.Default.AutoOpenLogOnScan);
    }

    [Fact]
    public void Offline_mode_and_auto_open_log_round_trip()
    {
        new SettingsService(SettingsPath).Update(s => s with { OfflineMode = true, AutoOpenLogOnScan = true });
        var loaded = new SettingsService(SettingsPath).Load();

        Assert.True(loaded.OfflineMode);
        Assert.True(loaded.AutoOpenLogOnScan);
    }

    [Fact]
    public void Older_settings_files_load_with_new_defaults()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, """{"schemaVersion":1,"accentPreset":"Cyan","fontPreset":"Mono"}""");

        var loaded = new SettingsService(SettingsPath).Load();

        Assert.Equal(AccentPreset.Cyan, loaded.AccentPreset);
        Assert.False(loaded.OfflineMode);
        Assert.False(loaded.AutoOpenLogOnScan);
    }

    [Fact]
    public void New_service_starts_with_defaults()
    {
        Assert.Equal(AppSettings.Default, new SettingsService(SettingsPath).Current);
    }

    [Fact]
    public void Load_returns_defaults_when_file_is_missing()
    {
        var service = new SettingsService(SettingsPath);

        Assert.Equal(AppSettings.Default, service.Load());
        Assert.False(File.Exists(SettingsPath));
    }

    [Fact]
    public void Save_and_load_round_trip()
    {
        var writer = new SettingsService(SettingsPath);
        Assert.True(writer.Update(s => s with { AccentPreset = AccentPreset.Cyan, FontPreset = FontPreset.Sans }));

        var reader = new SettingsService(SettingsPath);
        var loaded = reader.Load();

        Assert.Equal(AccentPreset.Cyan, loaded.AccentPreset);
        Assert.Equal(FontPreset.Sans, loaded.FontPreset);
        Assert.Equal(writer.Current, loaded);
    }

    [Theory]
    [InlineData(AccentPreset.MatrixGreen, FontPreset.VT323)]
    [InlineData(AccentPreset.VividOrange, FontPreset.Mono)]
    [InlineData(AccentPreset.Cyan, FontPreset.Sans)]
    [InlineData(AccentPreset.Amber, FontPreset.VT323)]
    [InlineData(AccentPreset.Silver, FontPreset.Mono)]
    public void Every_preset_round_trips(AccentPreset accent, FontPreset font)
    {
        new SettingsService(SettingsPath).Update(s => s with { AccentPreset = accent, FontPreset = font });
        var loaded = new SettingsService(SettingsPath).Load();

        Assert.Equal(accent, loaded.AccentPreset);
        Assert.Equal(font, loaded.FontPreset);
    }

    [Fact]
    public void Persisted_json_uses_readable_enum_names_and_no_personal_data()
    {
        new SettingsService(SettingsPath).Update(s => s with { AccentPreset = AccentPreset.VividOrange });
        var text = File.ReadAllText(SettingsPath);
        var json = JsonNode.Parse(text)!.AsObject();

        Assert.Equal("VividOrange", json["accentPreset"]!.GetValue<string>());
        Assert.Equal("VT323", json["fontPreset"]!.GetValue<string>());
        Assert.Equal(AppSettings.CurrentSchemaVersion, json["schemaVersion"]!.GetValue<int>());
        Assert.Equal(["schemaVersion", "accentPreset", "fontPreset", "offlineMode", "autoOpenLogOnScan"], json.Select(p => p.Key));
        Assert.DoesNotContain(Environment.UserName, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_directory, text, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{"accentPreset":"Pink","fontPreset":"VT323"}""")]
    [InlineData("""{"accentPreset":99,"fontPreset":"VT323"}""")]
    [InlineData("null")]
    [InlineData("")]
    public void Corrupt_or_invalid_file_falls_back_to_defaults(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, content);

        Assert.Equal(AppSettings.Default, new SettingsService(SettingsPath).Load());
        Assert.Equal(content, File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void Missing_properties_fall_back_to_their_defaults()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, """{"accentPreset":"Amber"}""");

        var loaded = new SettingsService(SettingsPath).Load();

        Assert.Equal(AccentPreset.Amber, loaded.AccentPreset);
        Assert.Equal(FontPreset.VT323, loaded.FontPreset);
    }

    [Fact]
    public void Update_raises_settings_changed_for_live_redraw()
    {
        var service = new SettingsService(SettingsPath);
        var raised = new List<AppSettings>();
        service.SettingsChanged += (_, s) => raised.Add(s);

        service.Update(s => s with { AccentPreset = AccentPreset.Silver });
        service.Update(s => s with { AccentPreset = AccentPreset.Silver }); // no-op: unchanged

        var only = Assert.Single(raised);
        Assert.Equal(AccentPreset.Silver, only.AccentPreset);
    }

    [Fact]
    public void Update_rejects_undefined_presets()
    {
        var service = new SettingsService(SettingsPath);

        Assert.Throws<ArgumentException>(() => service.Update(s => s with { AccentPreset = (AccentPreset)42 }));
        Assert.Equal(AppSettings.Default, service.Current);
    }

    [Fact]
    public void Default_path_is_under_application_data()
    {
        Assert.EndsWith(Path.Combine("LinuxCompatChecker", "settings.json"), SettingsService.DefaultSettingsFilePath, StringComparison.Ordinal);
    }
}
