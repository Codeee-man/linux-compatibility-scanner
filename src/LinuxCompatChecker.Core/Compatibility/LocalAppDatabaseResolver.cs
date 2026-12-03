using System.Text.Json;
using System.Text.RegularExpressions;
using LinuxCompatChecker.Core.Data;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Scanning;

namespace LinuxCompatChecker.Core.Compatibility;

/// <summary>
/// Resolves applications against the curated community database (<c>data/apps-db.json</c>) fully offline.
/// <para>
/// Deterministic matching, in priority order: exact display name → normalized display name → exact alias →
/// normalized alias (see <see cref="NameNormalizer"/>). If a tier matches more than one database entry, that
/// tier is treated as ambiguous and skipped, so a wrong rating is never shown. No fuzzy matching.
/// </para>
/// </summary>
public sealed partial class LocalAppDatabaseResolver
{
    /// <summary>Relative path (next to the executable) of the optional read-only override database.</summary>
    public static readonly string OverrideRelativePath = Path.Combine("data", "apps-db.json");

    private readonly Dictionary<string, List<AppDatabaseEntry>>[] _tiers;

    /// <summary>Creates a resolver over the given entries.</summary>
    public LocalAppDatabaseResolver(IEnumerable<AppDatabaseEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        Entries = entries.ToList();

        _tiers = Enumerable.Range(0, 4)
            .Select(_ => new Dictionary<string, List<AppDatabaseEntry>>(StringComparer.Ordinal))
            .ToArray();

        foreach (var entry in Entries)
        {
            Index(_tiers[0], NameNormalizer.NormalizeExact(entry.Name), entry);
            Index(_tiers[1], NameNormalizer.Normalize(entry.Name), entry);
            foreach (var alias in entry.Aliases)
            {
                Index(_tiers[2], NameNormalizer.NormalizeExact(alias), entry);
                Index(_tiers[3], NameNormalizer.Normalize(alias), entry);
            }
        }
    }

    /// <summary>Entries the resolver matches against.</summary>
    public IReadOnlyList<AppDatabaseEntry> Entries { get; }

    /// <summary>
    /// Loads the database: a valid <c>data/apps-db.json</c> next to the executable (read-only) takes precedence,
    /// otherwise the copy embedded at build time is used. An invalid override is ignored with a warning.
    /// </summary>
    /// <param name="baseDirectory">Directory to look for the override in (defaults to the app directory).</param>
    /// <param name="log">Optional log sink.</param>
    public static LocalAppDatabaseResolver LoadDefault(string? baseDirectory = null, ScanLog? log = null)
    {
        var overridePath = Path.Combine(baseDirectory ?? AppContext.BaseDirectory, OverrideRelativePath);
        if (File.Exists(overridePath))
        {
            try
            {
                var entries = AppDatabase.Parse(File.ReadAllText(overridePath));
                var problem = Validate(entries);
                if (problem is null)
                {
                    log?.Info($"Community database: using local override ({entries.Count} entries)");
                    return new LocalAppDatabaseResolver(entries);
                }

                log?.Warning($"Community database: local override ignored ({problem})");
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                log?.Warning("Community database: local override ignored (unreadable or invalid JSON)");
            }
        }

        var embedded = AppDatabase.LoadEmbedded();
        log?.Info($"Community database: {embedded.Count} entries loaded");
        return new LocalAppDatabaseResolver(embedded);
    }

    /// <summary>Returns a validation problem description, or <see langword="null"/> if the entries are valid.</summary>
    public static string? Validate(IReadOnlyList<AppDatabaseEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.Id) || !KebabCaseRegex().IsMatch(entry.Id))
            {
                return "invalid id";
            }

            if (!ids.Add(entry.Id))
            {
                return $"duplicate id '{entry.Id}'";
            }

            if (string.IsNullOrWhiteSpace(entry.Name) || entry.Aliases is null || entry.Aliases.Count == 0
                || entry.Aliases.Any(string.IsNullOrWhiteSpace))
            {
                return $"entry '{entry.Id}' has no name or aliases";
            }

            if (entry.Status is CompatibilityStatus.Unknown || !Enum.IsDefined(entry.Status))
            {
                return $"entry '{entry.Id}' has an invalid status";
            }
        }

        return null;
    }

    /// <summary>Finds the database entry for a display name, or <see langword="null"/>.</summary>
    public AppDatabaseEntry? FindMatch(string? displayName)
    {
        string[] keys =
        [
            NameNormalizer.NormalizeExact(displayName),
            NameNormalizer.Normalize(displayName),
            NameNormalizer.NormalizeExact(displayName),
            NameNormalizer.Normalize(displayName),
        ];

        for (var tier = 0; tier < _tiers.Length; tier++)
        {
            if (keys[tier].Length > 0
                && _tiers[tier].TryGetValue(keys[tier], out var matches)
                && matches.Count == 1)
            {
                return matches[0];
            }
        }

        return null;
    }

    /// <summary>Resolves an item, or returns <see langword="null"/> when it is not in the database.</summary>
    public CompatibilityResult? TryResolve(ScannedApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var entry = FindMatch(app.DisplayName);
        return entry is null
            ? null
            : new CompatibilityResult
            {
                App = app,
                Status = entry.Status,
                Notes = entry.Notes ?? string.Empty,
                SourceName = CompatibilitySources.CommunityDatabase,
                SourceUrl = entry.SourceUrl,
                MatchedEntryId = entry.Id,
            };
    }

    /// <summary>Resolves an item; unmatched items become <see cref="CompatibilityStatus.Unknown"/>.</summary>
    public CompatibilityResult Resolve(ScannedApp app) =>
        TryResolve(app) ?? new CompatibilityResult
        {
            App = app,
            Status = CompatibilityStatus.Unknown,
            Notes = "Not in the community database yet",
            SourceName = CompatibilitySources.CommunityDatabase,
        };

    private static void Index(Dictionary<string, List<AppDatabaseEntry>> index, string key, AppDatabaseEntry entry)
    {
        if (key.Length == 0)
        {
            return;
        }

        if (!index.TryGetValue(key, out var list))
        {
            list = [];
            index[key] = list;
        }

        if (!list.Contains(entry))
        {
            list.Add(entry);
        }
    }

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex KebabCaseRegex();
}
