using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LinuxCompatChecker.Core.Data;

/// <summary>Shared <see cref="JsonSerializerOptions"/> used across the solution.</summary>
public static class CompatJson
{
    /// <summary>
    /// Options for <c>data/apps-db.json</c>, exports and local settings:
    /// camelCase, string enums (integers rejected), indented, no trailing commas or comments.
    /// Relaxed escaping keeps names such as <c>Notepad++</c> readable; output is never embedded in HTML.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            ReadCommentHandling = JsonCommentHandling.Disallow,
            AllowTrailingCommas = false,
        };
        options.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
