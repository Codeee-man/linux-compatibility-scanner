namespace LinuxCompatChecker.Core.Scanning;

/// <summary>
/// An installed application or game found by a scanner. In-memory only: it deliberately carries no install
/// location, uninstall string, registry path or other machine-specific data, and is never persisted or transmitted.
/// </summary>
public sealed record ScannedApp
{
    /// <summary>Display name as reported by Windows or Steam.</summary>
    public required string DisplayName { get; init; }

    /// <summary>Publisher, if reported.</summary>
    public string? Publisher { get; init; }

    /// <summary>Version string, if reported.</summary>
    public string? Version { get; init; }

    /// <summary>Application or game.</summary>
    public AppItemType Type { get; init; } = AppItemType.Application;

    /// <summary>Scanner that found the item.</summary>
    public ScanSource Source { get; init; } = ScanSource.WindowsRegistry;

    /// <summary>Public Steam AppID for Steam games; <see langword="null"/> otherwise.</summary>
    public int? SteamAppId { get; init; }

    /// <summary>Public numeric GOG game ID for GOG games; <see langword="null"/> otherwise.</summary>
    public string? GogGameId { get; init; }

    /// <summary>
    /// Public Epic Games catalog app name (the manifest's <c>AppName</c>) for Epic games; <see langword="null"/>
    /// otherwise. Used only locally (identity and deduplication); never sent anywhere.
    /// </summary>
    public string? EpicAppName { get; init; }

    /// <summary>
    /// Public Epic Games catalog namespace (the manifest's <c>CatalogNamespace</c>), matched locally against
    /// AreWeAntiCheatYet <c>storeIds.epic.namespace</c>; <see langword="null"/> when unknown or not an Epic game.
    /// </summary>
    public string? EpicCatalogNamespace { get; init; }

    /// <summary>
    /// <see langword="true"/> when the item is a store game carrying a public store identifier (Steam AppID, GOG game
    /// ID or Epic app name). Store games are verified only through their platforms, never the community database.
    /// </summary>
    public bool HasStoreId => SteamAppId is not null || GogGameId is not null || EpicAppName is not null;
}
