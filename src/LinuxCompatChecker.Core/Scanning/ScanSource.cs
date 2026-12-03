namespace LinuxCompatChecker.Core.Scanning;

/// <summary>Where an installed item was discovered.</summary>
public enum ScanSource
{
    /// <summary>Windows "Uninstall" registry keys (HKLM, HKLM WOW6432Node, HKCU).</summary>
    WindowsRegistry = 0,

    /// <summary>Steam library <c>appmanifest_*.acf</c> files.</summary>
    Steam = 1,

    /// <summary>GOG Galaxy / GOG installer registry entries (<c>GOG.com\Games</c>).</summary>
    Gog = 2,

    /// <summary>Epic Games Launcher install manifests (<c>*.item</c>).</summary>
    Epic = 3,
}
