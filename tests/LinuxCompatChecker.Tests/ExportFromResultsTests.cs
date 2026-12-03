using System.Text;
using System.Text.Json.Nodes;
using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Export;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests;

public sealed class ExportFromResultsTests : IDisposable
{
    private static readonly ExportSanitizer Sanitizer = new(["jdoe", "DESKTOP-7Q2X9ZK"]);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "lcc-export-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static CompatibilityResult Result(string name, CompatibilityStatus status, string? publisher = null, int? steamAppId = null) => new()
    {
        App = steamAppId is { } id ? Apps.Steam(id, name) : Apps.Registry(name, publisher, "1.0.0"),
        Status = status,
        Notes = "irrelevant",
        SourceName = "test",
    };

    private static IReadOnlyList<CompatibilityResult> Selection() =>
    [
        Result("Some Tool 2.4.1 (x64)", CompatibilityStatus.Unknown, "Acme Corp"),
        Result("Some Tool 2.4.1 (x86)", CompatibilityStatus.Unknown),
        Result("Brand New Game", CompatibilityStatus.Unknown, steamAppId: 999001),
        Result("Google Chrome", CompatibilityStatus.Full, "Google LLC"),
        Result("Legacy App (C:\\Users\\jdoe\\Apps)", CompatibilityStatus.Unknown, "jdoe@DESKTOP-7Q2X9ZK"),
        Result(@"C:\Users\jdoe\portable.exe", CompatibilityStatus.Unknown),
    ];

    [Fact]
    public void Exports_only_unknown_items_with_unique_sorted_ids()
    {
        var array = JsonNode.Parse(UnknownAppExporter.ExportToJson(Selection(), Sanitizer))!.AsArray();

        Assert.Equal(["brand-new-game", "legacy-app", "some-tool"], array.Select(e => e!["id"]!.GetValue<string>()));
        Assert.DoesNotContain(array, e => e!["name"]!.GetValue<string>() == "Google Chrome");
    }

    [Fact]
    public void Entries_use_apps_db_shape_with_placeholders()
    {
        var array = JsonNode.Parse(UnknownAppExporter.ExportToJson(Selection(), Sanitizer))!.AsArray();
        var tool = array.Single(e => e!["id"]!.GetValue<string>() == "some-tool")!.AsObject();

        Assert.Equal(["id", "name", "aliases", "publisher", "status", "notes", "sourceUrl"], tool.Select(p => p.Key));
        Assert.Equal("Some Tool", tool["name"]!.GetValue<string>());
        Assert.Equal(["Some Tool 2.4.1 (x64)", "Some Tool 2.4.1 (x86)"], tool["aliases"]!.AsArray().Select(a => a!.GetValue<string>()));
        Assert.Equal("Acme Corp", tool["publisher"]!.GetValue<string>());
        Assert.Equal("Unknown", tool["status"]!.GetValue<string>());
        Assert.Equal("", tool["notes"]!.GetValue<string>());
        Assert.Equal("", tool["sourceUrl"]!.GetValue<string>());
    }

    [Fact]
    public void Export_contains_no_paths_identities_versions_or_steam_ids()
    {
        var json = UnknownAppExporter.ExportToJson(Selection(), Sanitizer);

        foreach (var forbidden in new[] { "jdoe", "DESKTOP-7Q2X9ZK", ":\\", "\\\\", "portable.exe", "999001", "1.0.0", "irrelevant" })
        {
            Assert.DoesNotContain(forbidden, json, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Empty_selection_exports_empty_array()
    {
        Assert.Equal("[]", UnknownAppExporter.ExportToJson([Result("Google Chrome", CompatibilityStatus.Full)], Sanitizer));
    }

    [Fact]
    public async Task ExportToFileAsync_writes_utf8_without_bom_and_matches_json()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "unknown-apps.json");

        var count = await UnknownAppExporter.ExportToFileAsync(path, Selection(), CancellationToken.None, Sanitizer);

        var bytes = await File.ReadAllBytesAsync(path);
        Assert.Equal(3, count);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        var text = Encoding.UTF8.GetString(bytes);
        Assert.Equal(UnknownAppExporter.ExportToJson(Selection(), Sanitizer) + "\n", text);
        Assert.DoesNotContain(_directory, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ExportToFileAsync_honors_cancellation()
    {
        Directory.CreateDirectory(_directory);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            UnknownAppExporter.ExportToFileAsync(Path.Combine(_directory, "x.json"), Selection(), cts.Token, Sanitizer));
    }
}
