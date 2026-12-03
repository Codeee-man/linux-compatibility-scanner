namespace LinuxCompatChecker.Core.Compatibility;

/// <summary>Display names and public URLs of the compatibility sources.</summary>
public static class CompatibilitySources
{
    /// <summary>Community database (<c>data/apps-db.json</c>).</summary>
    public const string CommunityDatabase = "Community database";

    /// <summary>ProtonDB.</summary>
    public const string ProtonDb = "ProtonDB";

    /// <summary>AreWeAntiCheatYet.</summary>
    public const string AreWeAntiCheatYet = "AreWeAntiCheatYet";

    /// <summary>AreWeAntiCheatYet website.</summary>
    public const string AreWeAntiCheatYetUrl = "https://areweanticheatyet.com/";

    /// <summary>Note used when an online lookup could not be completed.</summary>
    public const string LookupUnavailableNote = "Offline / lookup unavailable";

    /// <summary>Flathub, verified publishers only.</summary>
    public const string FlathubVerified = "Flathub (Verified)";

    /// <summary>Note for apps resolved from a verified Flathub component.</summary>
    public const string FlathubVerifiedNote = "Official verified Linux build on Flathub";

    /// <summary>GOG catalog.</summary>
    public const string GogCatalog = "GOG Catalog";

    /// <summary>Note for GOG games with a native Linux build.</summary>
    public const string GogNativeLinuxNote = "Official native Linux build on GOG";

    /// <summary>Note for GOG games without a native Linux build and no community database entry.</summary>
    public const string GogWindowsOnlyNote = "GOG Windows release — no native Linux build (check Wine/Lutris/Heroic)";

    /// <summary>Fallback GOG store URL.</summary>
    public const string GogStoreUrl = "https://www.gog.com/";

    /// <summary>Epic Games (platform games found in Epic Games Launcher manifests).</summary>
    public const string EpicGames = "Epic Games";

    /// <summary>Note for Epic games whose anti-cheat is listed as supported/running on Linux by AreWeAntiCheatYet.</summary>
    public const string EpicAntiCheatSupportedNote = "Epic Games title — anti-cheat supported on Linux (check Heroic/Lutris/Wine)";

    /// <summary>Note for Epic games without a blocking AreWeAntiCheatYet verdict.</summary>
    public const string EpicWindowsReleaseNote = "Epic Games Windows release — verify Wine/Proton support via Heroic/Lutris";

    /// <summary>
    /// Note for registry-only (standalone launcher) games whose anti-cheat AreWeAntiCheatYet lists as supported/running.
    /// </summary>
    public const string AntiCheatSupportedNote = "Anti-cheat supported on Linux (verify Wine/Proton compatibility)";

    /// <summary>Public ProtonDB page for a Steam AppID.</summary>
    public static string ProtonDbAppUrl(int appId) => $"https://www.protondb.com/app/{appId}";
}
