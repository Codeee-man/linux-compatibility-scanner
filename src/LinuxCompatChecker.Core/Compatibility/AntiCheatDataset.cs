using System.Globalization;
using System.Text.Json;

namespace LinuxCompatChecker.Core.Compatibility;

/// <summary>
/// In-memory AreWeAntiCheatYet dataset for one scan session, indexed by Steam AppID, Epic Games catalog namespace and
/// normalized title.
/// </summary>
public sealed class AntiCheatDataset
{
    private readonly Dictionary<int, AntiCheatInfo> _bySteamId = [];
    private readonly Dictionary<string, AntiCheatInfo> _byEpicNamespace = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AntiCheatInfo> _byName = new(StringComparer.Ordinal);
    private readonly HashSet<string> _ambiguousNames = new(StringComparer.Ordinal);

    private AntiCheatDataset(IReadOnlyList<AntiCheatInfo> games, bool isAvailable, string? unavailableReason)
    {
        Games = games;
        IsAvailable = isAvailable;
        UnavailableReason = unavailableReason;

        foreach (var game in games)
        {
            if (game.SteamAppId is { } id)
            {
                _bySteamId.TryAdd(id, game);
            }

            if (!string.IsNullOrWhiteSpace(game.EpicNamespace))
            {
                _byEpicNamespace.TryAdd(game.EpicNamespace.Trim(), game);
            }

            var key = NameNormalizer.Normalize(game.Name);
            if (key.Length > 0 && !_byName.TryAdd(key, game) && !ReferenceEquals(_byName[key], game))
            {
                _ambiguousNames.Add(key);
            }
        }
    }

    /// <summary>All games in the dataset.</summary>
    public IReadOnlyList<AntiCheatInfo> Games { get; }

    /// <summary><see langword="false"/> when the dataset could not be downloaded or parsed.</summary>
    public bool IsAvailable { get; }

    /// <summary>Short reason when <see cref="IsAvailable"/> is <see langword="false"/>.</summary>
    public string? UnavailableReason { get; }

    /// <summary>An empty dataset representing a failed download.</summary>
    public static AntiCheatDataset Unavailable(string reason) => new([], isAvailable: false, reason);

    /// <summary>Builds a dataset from already-parsed games.</summary>
    public static AntiCheatDataset FromGames(IEnumerable<AntiCheatInfo> games) => new(games.ToList(), isAvailable: true, null);

    /// <summary>Finds a game by Steam AppID first, then by exact normalized title.</summary>
    public AntiCheatInfo? Find(int? steamAppId, string? name) => Find(steamAppId, epicNamespace: null, name);

    /// <summary>
    /// Finds a game by Steam AppID first, then by Epic Games catalog namespace (<c>storeIds.epic.namespace</c>), then by
    /// exact normalized title.
    /// </summary>
    public AntiCheatInfo? Find(int? steamAppId, string? epicNamespace, string? name)
    {
        if (steamAppId is { } id && _bySteamId.TryGetValue(id, out var byId))
        {
            return byId;
        }

        if (!string.IsNullOrWhiteSpace(epicNamespace) && _byEpicNamespace.TryGetValue(epicNamespace.Trim(), out var byEpic))
        {
            return byEpic;
        }

        var key = NameNormalizer.Normalize(name);
        return key.Length > 0 && _byName.TryGetValue(key, out var byName) ? byName : null;
    }

    /// <summary>Minimum length of a single-word title for <see cref="FindByDistinctiveTitle"/>.</summary>
    public const int MinSingleWordTitleLength = 6;

    /// <summary>
    /// Finds a game by exact normalized title for items that carry no store ID (e.g. Windows registry entries of
    /// standalone launcher games). Collision guard: titles shared by several dataset entries are ambiguous and skipped,
    /// and single-word titles shorter than <see cref="MinSingleWordTitleLength"/> characters (e.g. <c>Rust</c>,
    /// <c>Squad</c>) are skipped because they collide with ordinary desktop application names.
    /// </summary>
    public AntiCheatInfo? FindByDistinctiveTitle(string? name)
    {
        var key = NameNormalizer.Normalize(name);
        return IsDistinctiveTitleKey(key) && !_ambiguousNames.Contains(key) && _byName.TryGetValue(key, out var game) ? game : null;
    }

    /// <summary>
    /// <see langword="true"/> when a normalized title is specific enough for title-only matching: several words with at
    /// least three letters in total, or one word of at least <see cref="MinSingleWordTitleLength"/> characters containing
    /// a letter.
    /// </summary>
    public static bool IsDistinctiveTitleKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        var letters = key.Count(char.IsLetter);
        return key.Contains(' ', StringComparison.Ordinal)
            ? letters >= 3
            : key.Length >= MinSingleWordTitleLength && letters > 0;
    }

    /// <summary>Parses the AreWeAntiCheatYet <c>games.json</c> array. Malformed items are skipped.</summary>
    /// <exception cref="JsonException">The document is not a JSON array.</exception>
    public static AntiCheatDataset Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("AreWeAntiCheatYet dataset must be a JSON array.");
        }

        var games = new List<AntiCheatInfo>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("name", out var nameElement)
                || nameElement.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(nameElement.GetString()))
            {
                continue;
            }

            games.Add(new AntiCheatInfo(
                Name: nameElement.GetString()!.Trim(),
                Status: ParseStatus(GetString(item, "status")),
                AntiCheats: GetStringArray(item, "anticheats"),
                SteamAppId: GetSteamAppId(item),
                Slug: GetString(item, "slug"),
                EpicNamespace: GetEpicNamespace(item)));
        }

        return FromGames(games);
    }

    /// <summary>Maps an AreWeAntiCheatYet status string (case-insensitive).</summary>
    public static AntiCheatStatus ParseStatus(string? status) => status?.Trim().ToLowerInvariant() switch
    {
        "supported" => AntiCheatStatus.Supported,
        "running" => AntiCheatStatus.Running,
        "planned" => AntiCheatStatus.Planned,
        "broken" => AntiCheatStatus.Broken,
        "denied" => AntiCheatStatus.Denied,
        _ => AntiCheatStatus.Unknown,
    };

    private static string? GetString(JsonElement item, string property) =>
        item.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static IReadOnlyList<string> GetStringArray(JsonElement item, string property) =>
        item.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(e.GetString()))
                .Select(e => e.GetString()!.Trim())
                .ToList()
            : [];

    // "storeIds": { "epic": { "namespace": "fn", "slug": "fortnite" } }
    private static string? GetEpicNamespace(JsonElement item)
    {
        if (!item.TryGetProperty("storeIds", out var stores) || stores.ValueKind != JsonValueKind.Object
            || !stores.TryGetProperty("epic", out var epic) || epic.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var ns = GetString(epic, "namespace")?.Trim();
        return string.IsNullOrEmpty(ns) ? null : ns;
    }

    private static int? GetSteamAppId(JsonElement item)
    {
        if (!item.TryGetProperty("storeIds", out var stores) || stores.ValueKind != JsonValueKind.Object
            || !stores.TryGetProperty("steam", out var steam))
        {
            return null;
        }

        return steam.ValueKind switch
        {
            JsonValueKind.Number when steam.TryGetInt32(out var n) && n > 0 => n,
            JsonValueKind.String when int.TryParse(steam.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var s) && s > 0 => s,
            _ => null,
        };
    }
}
