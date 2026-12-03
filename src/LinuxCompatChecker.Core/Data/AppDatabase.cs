using System.Text.Json;
using LinuxCompatChecker.Core.Models;

namespace LinuxCompatChecker.Core.Data;

/// <summary>Loads the curated community compatibility database (<c>data/apps-db.json</c>).</summary>
public static class AppDatabase
{
    /// <summary>Manifest resource name of the copy of <c>data/apps-db.json</c> embedded in this assembly.</summary>
    public const string EmbeddedResourceName = "LinuxCompatChecker.Data.apps-db.json";

    /// <summary>Parses database JSON text.</summary>
    /// <exception cref="JsonException">The JSON is malformed or does not match the model.</exception>
    public static IReadOnlyList<AppDatabaseEntry> Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return JsonSerializer.Deserialize<List<AppDatabaseEntry>>(json, CompatJson.Options)
            ?? throw new JsonException("The compatibility database must be a JSON array.");
    }

    /// <summary>Reads the database text embedded in the assembly at build time.</summary>
    public static string ReadEmbeddedJson()
    {
        using var stream = typeof(AppDatabase).Assembly.GetManifestResourceStream(EmbeddedResourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{EmbeddedResourceName}' is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Parses the database embedded in the assembly at build time.</summary>
    public static IReadOnlyList<AppDatabaseEntry> LoadEmbedded() => Parse(ReadEmbeddedJson());
}
