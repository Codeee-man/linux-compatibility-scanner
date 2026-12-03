using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using LinuxCompatChecker.Core.Data;
using LinuxCompatChecker.Core.Export;
using LinuxCompatChecker.Core.Models;

namespace LinuxCompatChecker.Tests;

public sealed class UnknownAppExportTests
{
    private const string FakeUser = "jdoe";
    private const string FakeMachine = "DESKTOP-7Q2X9ZK";

    private static readonly ExportSanitizer Sanitizer = new([FakeUser, FakeMachine, "CORPDOMAIN"]);

    private static UnknownAppExportEntry Create(string name, string? publisher = null, params string[] aliases) =>
        UnknownAppExportEntry.TryCreate(name, publisher, aliases, Sanitizer)
            ?? throw new InvalidOperationException("Expected an export entry.");

    [Fact]
    public void Defaults_status_to_unknown_with_empty_placeholders()
    {
        var entry = Create("Some Tool", "Acme");

        Assert.Equal(CompatibilityStatus.Unknown, entry.Status);
        Assert.Equal(string.Empty, entry.Notes);
        Assert.Equal(string.Empty, entry.SourceUrl);
        Assert.Equal("Acme", entry.Publisher);
        Assert.Equal(["Some Tool"], entry.Aliases);
    }

    [Fact]
    public void Serializes_exactly_the_apps_db_fields_in_schema_order()
    {
        var json = UnknownAppExporter.ToJson([Create("Some Tool", "Acme")]);
        var obj = JsonNode.Parse(json)!.AsArray().Single()!.AsObject();

        Assert.Equal(["id", "name", "aliases", "publisher", "status", "notes", "sourceUrl"], obj.Select(p => p.Key));
        Assert.Equal("Unknown", obj["status"]!.GetValue<string>());
        Assert.Equal("some-tool", obj["id"]!.GetValue<string>());
    }

    [Fact]
    public void Export_type_has_no_path_or_identity_properties()
    {
        var forbidden = new[] { "path", "location", "dir", "folder", "user", "machine", "computer", "sid", "hardware", "registry", "uninstall" };
        var names = typeof(UnknownAppExportEntry).GetProperties().Select(p => p.Name.ToLowerInvariant());

        Assert.DoesNotContain(names, n => forbidden.Any(n.Contains));
    }

    [Fact]
    public void Exported_snippet_is_pasteable_into_apps_db_after_status_is_set()
    {
        var json = UnknownAppExporter.ToJson([Create("Notepad++ (64-bit x64)", "Notepad++ Team", "Notepad++")]);

        // Model round-trip: an exported snippet deserializes into the curated database model.
        var parsed = AppDatabase.Parse(json);
        var entry = parsed.Single();
        Assert.Equal("notepad-plus-plus", entry.Id);
        Assert.Equal("Notepad++", entry.Name);
        Assert.Equal(["Notepad++ (64-bit x64)", "Notepad++"], entry.Aliases);

        // Schema round-trip: once a contributor fills status / sourceUrl, it validates against the curated schema.
        var array = JsonNode.Parse(json)!.AsArray();
        var obj = array.Single()!.AsObject();
        obj["status"] = "Partial";
        obj["sourceUrl"] = "https://example.org/notepad-plus-plus";
        obj["notes"] = "Runs under Wine.";

        var schema = JsonSchema.FromText(TestData.ReadSchema());
        var result = schema.Evaluate(array, new EvaluationOptions { RequireFormatValidation = true });
        Assert.True(result.IsValid);
    }

    [Fact]
    public void Untouched_export_is_rejected_by_curated_schema_because_status_is_unknown()
    {
        var json = UnknownAppExporter.ToJson([Create("Some Tool")]);
        var schema = JsonSchema.FromText(TestData.ReadSchema());

        Assert.False(schema.Evaluate(JsonNode.Parse(json)).IsValid);
    }

    [Theory]
    [InlineData(@"Some Tool C:\Users\jdoe\AppData\Local\SomeTool\tool.exe")]
    [InlineData(@"Some Tool (C:\Program Files\Some Tool)")]
    [InlineData(@"Some Tool C:\Program Files (x86)\Some Tool\bin\tool.exe")]
    [InlineData(@"Some Tool ""C:\Program Files\Some Tool\tool.exe"" /uninstall")]
    [InlineData(@"Some Tool D:/Games/SomeTool")]
    [InlineData(@"Some Tool \\fileserver\share\apps")]
    [InlineData(@"Some Tool \\fileserver\share\My Apps\tool")]
    [InlineData(@"Some Tool %LOCALAPPDATA%\Programs\SomeTool")]
    [InlineData(@"Some Tool /home/jdoe/.wine/drive_c")]
    [InlineData(@"Some Tool S-1-5-21-3623811015-3361044348-30300820-1013")]
    [InlineData(@"Some Tool {6F9619FF-8B86-D011-B42D-00C04FC964FF}")]
    [InlineData(@"Some Tool (jdoe)")]
    [InlineData(@"Some Tool - DESKTOP-7Q2X9ZK")]
    [InlineData(@"Some Tool for JDoe")]
    [InlineData("Some Tool licensed to jane.doe@example.com")]
    public void Sanitizer_strips_paths_and_identifiers(string raw)
    {
        var entry = Create(raw, publisher: raw, aliases: raw);
        var json = UnknownAppExporter.ToJson([entry]);

        Assert.StartsWith("Some Tool", entry.Name, StringComparison.Ordinal);
        AssertNoPii(json);
    }

    [Theory]
    [InlineData(@"Some Tool (C:\Program Files\Some Tool)", "Some Tool")]
    [InlineData(@"Some Tool ""C:\Program Files\Some Tool\tool.exe""", "Some Tool")]
    [InlineData(@"Some Tool [D:\Games]", "Some Tool")]
    [InlineData(@"Some Tool (jdoe)", "Some Tool")]
    public void Sanitizer_removes_leftover_empty_wrappers(string raw, string expected)
    {
        Assert.Equal(expected, Sanitizer.SanitizeText(raw));
    }

    [Theory]
    [InlineData(@"Some Tool file:///C:/Users/jdoe/AppData/tool.exe")]
    [InlineData(@"Some Tool Users\jdoe\Downloads\tool")]
    [InlineData(@"Some Tool ~/Games/tool")]
    [InlineData(@"Some Tool /mnt/c/Users/jdoe/tool")]
    [InlineData(@"Some Tool (D:)")]
    [InlineData(@"Some Tool E:")]
    [InlineData(@"Some Tool \\NAS-01\Media\My Games\tool.exe")]
    [InlineData(@"Some Tool C:\Users\jdoe\Program Files (x86)\Tool (Beta)\bin")]
    public void Sanitizer_strips_additional_path_forms(string raw)
    {
        var sanitized = Sanitizer.SanitizeText(raw);

        Assert.Equal("Some Tool", sanitized);
    }

    [Theory]
    [InlineData("AC/DC Live")]
    [InlineData("Re:Zero Starting Life")]
    [InlineData("X: Beyond the Frontier")]
    [InlineData("Fallout: New Vegas")]
    [InlineData("Command & Conquer")]
    [InlineData("S.T.A.L.K.E.R. 2")]
    [InlineData("Half-Life 2")]
    [InlineData("Node.js")]
    [InlineData("C# Dev Kit")]
    [InlineData("Microsoft Visual C++ 2015-2022 Redistributable (x64)")]
    [InlineData("Tom Clancy's Rainbow Six Siege")]
    [InlineData("Users Guide Viewer")]
    [InlineData("Proton VPN")]
    public void Sanitizer_does_not_corrupt_ordinary_names(string name)
    {
        Assert.Equal(name, Sanitizer.SanitizeText(name));
    }

    [Fact]
    public void Short_sensitive_tokens_are_ignored()
    {
        var sanitizer = new ExportSanitizer(["PC", "jo"]);

        Assert.Equal("PC Manager Pro", sanitizer.SanitizeText("PC Manager Pro"));
    }

    [Fact]
    public void Sanitizer_keeps_ordinary_names_intact()
    {
        Assert.Equal("Adobe Photoshop 2025", Sanitizer.SanitizeText("  Adobe   Photoshop 2025 "));
        Assert.Equal("Notepad++ (64-bit x64)", Sanitizer.SanitizeText("Notepad++ (64-bit x64)"));
        Assert.Equal("Microsoft Visual C++ 2015-2022 Redistributable (x64)", Sanitizer.SanitizeText("Microsoft Visual C++ 2015-2022 Redistributable (x64)"));
    }

    [Fact]
    public void TryCreate_returns_null_when_nothing_remains()
    {
        Assert.Null(UnknownAppExportEntry.TryCreate(@"C:\Users\jdoe\tool.exe", sanitizer: Sanitizer));
        Assert.Null(UnknownAppExportEntry.TryCreate("   ", sanitizer: Sanitizer));
    }

    [Fact]
    public void Aliases_are_sanitized_and_deduplicated()
    {
        var entry = Create("Some Tool", null, "some tool", @"Some Tool C:\Tools", "Some Tool Pro", "");

        Assert.Equal(["Some Tool", "Some Tool Pro"], entry.Aliases);
    }

    [Theory]
    [InlineData("Visual Studio Code", "visual-studio-code")]
    [InlineData("Notepad++", "notepad-plus-plus")]
    [InlineData("Paint.NET 5.1", "paint-net-5-1")]
    [InlineData("Crème Brûlée Editor", "creme-brulee-editor")]
    [InlineData("C# Dev Kit", "c-sharp-dev-kit")]
    [InlineData("Tom & Jerry", "tom-and-jerry")]
    [InlineData("  --Weird__Name--  ", "weird-name")]
    public void Ids_are_kebab_case(string name, string expected)
    {
        Assert.Equal(expected, IdGenerator.ToKebabCaseId(name));
    }

    [Fact]
    public void Non_latin_names_get_stable_fallback_id()
    {
        var id = IdGenerator.ToKebabCaseId("テスト");

        Assert.Matches("^unknown-app-[0-9a-f]{8}$", id);
        Assert.Equal(id, IdGenerator.ToKebabCaseId("テスト"));
    }

    [Fact]
    public void Exporter_merges_entries_with_the_same_id()
    {
        var json = UnknownAppExporter.ToJson([Create("Some Tool 1.0 (x64)", "Acme"), Create("Some Tool 2.0 (x86)")]);
        var entry = JsonNode.Parse(json)!.AsArray().Single()!;

        Assert.Equal("some-tool", entry["id"]!.GetValue<string>());
        Assert.Equal("Some Tool", entry["name"]!.GetValue<string>());
        Assert.Equal(["Some Tool 1.0 (x64)", "Some Tool 2.0 (x86)"], entry["aliases"]!.AsArray().Select(a => a!.GetValue<string>()));
        Assert.Equal("Acme", entry["publisher"]!.GetValue<string>());
    }

    [Fact]
    public void Exporter_deduplicates_and_sorts_by_id()
    {
        var json = UnknownAppExporter.ToJson([Create("Zeta App"), Create("Alpha App"), Create("zeta app")]);
        var ids = JsonNode.Parse(json)!.AsArray().Select(n => n!["id"]!.GetValue<string>());

        Assert.Equal(["alpha-app", "zeta-app"], ids);
    }

    [Fact]
    public void Exporter_keeps_plus_signs_readable()
    {
        var json = UnknownAppExporter.ToJson([Create("Notepad++")]);
        Assert.Contains("\"Notepad++\"", json, StringComparison.Ordinal);
    }

    private static void AssertNoPii(string json)
    {
        using var _ = JsonDocument.Parse(json);
        string[] forbidden = [FakeUser, FakeMachine, ":\\", ":/", "\\\\", "%", "/home/", "S-1-5-", "6F9619FF", "@"];
        foreach (var token in forbidden)
        {
            Assert.DoesNotContain(token, json, StringComparison.OrdinalIgnoreCase);
        }
    }
}
