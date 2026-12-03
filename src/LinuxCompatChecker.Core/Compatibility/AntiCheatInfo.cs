namespace LinuxCompatChecker.Core.Compatibility;

/// <summary>Linux support status reported by AreWeAntiCheatYet.</summary>
public enum AntiCheatStatus
{
    /// <summary>Status not recognized.</summary>
    Unknown = 0,

    /// <summary>Anti-cheat officially supports Linux / Proton.</summary>
    Supported = 1,

    /// <summary>Runs, but without official support.</summary>
    Running = 2,

    /// <summary>Support announced but not available.</summary>
    Planned = 3,

    /// <summary>Anti-cheat prevents the game from working.</summary>
    Broken = 4,

    /// <summary>Developer deliberately blocks Linux / Proton.</summary>
    Denied = 5,
}

/// <summary>One game from the AreWeAntiCheatYet dataset (public data only).</summary>
/// <param name="Name">Game title.</param>
/// <param name="Status">Linux anti-cheat status.</param>
/// <param name="AntiCheats">Anti-cheat products used (e.g. <c>BattlEye</c>).</param>
/// <param name="SteamAppId">Public Steam AppID, if listed.</param>
/// <param name="Slug">AreWeAntiCheatYet slug, if listed.</param>
/// <param name="EpicNamespace">Public Epic Games catalog namespace (<c>storeIds.epic.namespace</c>), if listed.</param>
public sealed record AntiCheatInfo(
    string Name,
    AntiCheatStatus Status,
    IReadOnlyList<string> AntiCheats,
    int? SteamAppId,
    string? Slug,
    string? EpicNamespace = null)
{
    /// <summary><see langword="true"/> for <see cref="AntiCheatStatus.Broken"/> and <see cref="AntiCheatStatus.Denied"/>.</summary>
    public bool IsBlocking => Status is AntiCheatStatus.Broken or AntiCheatStatus.Denied;

    /// <summary>Anti-cheat names joined with <c> / </c>.</summary>
    public string AntiCheatList => string.Join(" / ", AntiCheats);
}
