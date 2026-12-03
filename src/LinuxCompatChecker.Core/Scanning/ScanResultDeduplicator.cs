using LinuxCompatChecker.Core.Compatibility;

namespace LinuxCompatChecker.Core.Scanning;

/// <summary>
/// Merges duplicate items found by multiple scanners (or multiple registry hives) by normalized display name.
/// Store entries always win over plain registry entries because they carry a public store identifier: Steam
/// (<see cref="ScannedApp.SteamAppId"/>) first, then GOG (<see cref="ScannedApp.GogGameId"/>), then Epic Games
/// (<see cref="ScannedApp.EpicAppName"/>), then the Windows registry. Missing publisher/version data is filled from
/// the duplicates. Distinct IDs of the same store are never merged.
/// </summary>
public static class ScanResultDeduplicator
{
    /// <summary>Returns de-duplicated items in first-seen order.</summary>
    public static IReadOnlyList<ScannedApp> Deduplicate(IEnumerable<ScannedApp> apps)
    {
        ArgumentNullException.ThrowIfNull(apps);

        var groups = new List<List<ScannedApp>>();
        var byKey = new Dictionary<string, List<List<ScannedApp>>>(StringComparer.Ordinal);

        foreach (var app in apps)
        {
            var key = NameNormalizer.Normalize(app.DisplayName);
            if (key.Length == 0)
            {
                key = NameNormalizer.NormalizeExact(app.DisplayName);
            }

            if (!byKey.TryGetValue(key, out var candidates))
            {
                candidates = [];
                byKey[key] = candidates;
            }

            var target = candidates.FirstOrDefault(group => CanJoin(group, app));
            if (target is null)
            {
                target = [];
                candidates.Add(target);
                groups.Add(target);
            }

            target.Add(app);
        }

        return groups.Select(Merge).ToList();
    }

    private static bool CanJoin(List<ScannedApp> group, ScannedApp app)
    {
        if (app.SteamAppId is not null)
        {
            var existingSteam = group.FirstOrDefault(a => a.SteamAppId is not null);
            if (existingSteam is not null && existingSteam.SteamAppId != app.SteamAppId)
            {
                return false;
            }
        }

        if (app.GogGameId is not null)
        {
            var existingGog = group.FirstOrDefault(a => a.GogGameId is not null);
            if (existingGog is not null && !string.Equals(existingGog.GogGameId, app.GogGameId, StringComparison.Ordinal))
            {
                return false;
            }
        }

        if (app.EpicAppName is not null)
        {
            var existingEpic = group.FirstOrDefault(a => a.EpicAppName is not null);
            if (existingEpic is not null && !string.Equals(existingEpic.EpicAppName, app.EpicAppName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static ScannedApp Merge(List<ScannedApp> group)
    {
        var preferred = group.FirstOrDefault(a => a.SteamAppId is not null)
            ?? group.FirstOrDefault(a => a.GogGameId is not null)
            ?? group.FirstOrDefault(a => a.EpicAppName is not null)
            ?? group[0];
        return preferred with
        {
            Publisher = preferred.Publisher ?? group.Select(a => a.Publisher).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p)),
            Version = preferred.Version ?? group.Select(a => a.Version).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)),
        };
    }
}
