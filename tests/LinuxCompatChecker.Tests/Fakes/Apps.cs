using LinuxCompatChecker.Core.Scanning;

namespace LinuxCompatChecker.Tests.Fakes;

internal static class Apps
{
    public static ScannedApp Registry(string name, string? publisher = null, string? version = null) => new()
    {
        DisplayName = name,
        Publisher = publisher,
        Version = version,
        Type = AppItemType.Application,
        Source = ScanSource.WindowsRegistry,
    };

    public static ScannedApp Gog(string gameId, string name) => new()
    {
        DisplayName = name,
        Publisher = "GOG.com",
        Type = AppItemType.Game,
        Source = ScanSource.Gog,
        GogGameId = gameId,
    };

    public static ScannedApp Epic(string appName, string name, string? catalogNamespace = null) => new()
    {
        DisplayName = name,
        Publisher = "Epic Games",
        Type = AppItemType.Game,
        Source = ScanSource.Epic,
        EpicAppName = appName,
        EpicCatalogNamespace = catalogNamespace,
    };

    public static ScannedApp Steam(int appId, string name) => new()
    {
        DisplayName = name,
        Type = AppItemType.Game,
        Source = ScanSource.Steam,
        SteamAppId = appId,
    };
}
