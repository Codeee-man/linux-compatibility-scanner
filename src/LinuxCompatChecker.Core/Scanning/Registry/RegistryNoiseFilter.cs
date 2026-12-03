using System.Text.RegularExpressions;

namespace LinuxCompatChecker.Core.Scanning.Registry;

/// <summary>
/// Decides which Uninstall registry entries are system noise rather than user-facing desktop applications:
/// hidden system components, Windows updates / hotfixes / MSI patches, runtimes, redistributables, SDK
/// sub-components, Windows OS functionality packages, hardware drivers and OEM driver utilities (including localized
/// Czech/German/French/Spanish/Polish names), background services/updaters/telemetry agents, browser-installed PWAs,
/// non-executable game bonus content, and <c>Steam App &lt;id&gt;</c> entries (handled by the Steam scanner instead).
/// Trademark marks (<c>(R)</c>, <c>®</c>, <c>™</c>) are ignored when matching names.
/// </summary>
public static partial class RegistryNoiseFilter
{
    private static readonly HashSet<string> UpdateReleaseTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Update", "Security Update", "Hotfix", "Service Pack", "Update Rollup", "Critical Update",
    };

    /// <summary>Returns <see langword="true"/> if the entry should be hidden from scan results.</summary>
    public static bool IsNoise(RegistryUninstallEntry entry) => GetNoiseReason(entry) is not null;

    /// <summary>Returns a short reason when the entry is noise, otherwise <see langword="null"/>.</summary>
    public static string? GetNoiseReason(RegistryUninstallEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (string.IsNullOrWhiteSpace(entry.DisplayName))
        {
            return "missing DisplayName";
        }

        if (entry.SystemComponent)
        {
            return "system component";
        }

        if (!string.IsNullOrWhiteSpace(entry.ParentKeyName))
        {
            return "child update of another product";
        }

        if (entry.ReleaseType is { } releaseType && UpdateReleaseTypes.Contains(releaseType.Trim()))
        {
            return "Windows update / hotfix";
        }

        if (SteamAppRegex().IsMatch(entry.KeyName) || SteamAppRegex().IsMatch(entry.DisplayName))
        {
            return "Steam app (handled by the Steam scanner)";
        }

        if (KbKeyRegex().IsMatch(entry.KeyName) || KbNameRegex().IsMatch(entry.DisplayName))
        {
            return "Windows update / MSI patch";
        }

        if (!string.IsNullOrWhiteSpace(entry.Publisher) && BrowserPwaPublisherRegex().IsMatch(entry.Publisher.Trim()))
        {
            return "browser-installed web app (PWA)";
        }

        var name = WhitespaceRegex().Replace(TrademarkRegex().Replace(entry.DisplayName, " "), " ").Trim();

        if (RuntimeRegex().IsMatch(name))
        {
            return "runtime / redistributable";
        }

        if (SdkComponentRegex().IsMatch(name))
        {
            return "SDK / development sub-component";
        }

        if (WindowsFunctionalityRegex().IsMatch(name))
        {
            return "Windows functionality / system infrastructure";
        }

        if (DriverRegex().IsMatch(name))
        {
            return "hardware driver / OEM driver utility";
        }

        if (BackgroundServiceRegex().IsMatch(name))
        {
            return "background service / updater";
        }

        if (BonusContentRegex().IsMatch(name))
        {
            return "game bonus content";
        }

        return null;
    }

    [GeneratedRegex(@"\((?:R|TM|C)\)|[®™©]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TrademarkRegex();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();

    // Chromium browsers register installed PWAs with the browser profile/product path as Publisher, e.g.
    // "BraveSoftware\Brave-Browser", "Google\Chrome", "Microsoft\Edge". The browsers themselves use company names.
    [GeneratedRegex(
        @"^(?:BraveSoftware|Google|Microsoft|Opera Software|Vivaldi|Chromium|Yandex|Naver|Thorium|Ungoogled)\\[^\\]+$|^(?:Vivaldi|Chromium)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BrowserPwaPublisherRegex();

    [GeneratedRegex(
        @"Speech Recognition Language|Speech Platform Runtime|^Kinect for Windows Speech" +
        @"|^Microsoft Windows Application Compatibility|^Microsoft Update Health Tools|^Windows PC Health Check" +
        @"|^Update for Windows|^(?:Microsoft )?Windows App Runtime|^(?:Microsoft )?Windows App SDK|^Microsoft Windows Desktop Runtime" +
        @"|^Microsoft Edge WebView2|^Microsoft GameInput|^Gaming Services$|^Xbox (?:Services?|Identity Provider|Live|Game Speech Window|TCUI)\b" +
        @"|^(?:Microsoft )?DirectX\b|\b(?:OpenCL|OpenGL|Vulkan)\b.*Compatibility Pack" +
        @"|^(?:Microsoft )?ODBC Driver|SQL Server.*Native Client|^(?:Microsoft )?MSXML|^Microsoft Policy Platform|^Microsoft WSE\b" +
        @"|^Microsoft Visual Studio (?:Installer|Setup |Tools for Applications)|^(?:Microsoft )?Visual Studio(?: \d{4})? Build Tools" +
        @"|^Microsoft Visual Studio \d{4} Build Tools",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WindowsFunctionalityRegex();

    [GeneratedRegex(
        // NVIDIA drivers in English / Czech / German / French / Spanish / Polish; NVIDIA App and GeForce Experience are kept.
        @"^NVIDIA .*(?:Driver|Ovlada|Treiber|Pilote|Controlador|Sterownik)" +
        @"|^NVIDIA (?:HD Audio|PhysX|Systémový software PhysX|USBC|FrameView SDK|Backend)\b|^NVIDIA .*PhysX" +
        @"|^AMD (?:Chipset Software|Install Manager)" +
        @"|^Intel (?:Graphics (?:Software|Driver|Command Center)|Driver & Support Assistant|Wireless Bluetooth|PROSet|Management Engine|Chipset|Serial IO|Dynamic Tuning|Rapid Storage|Optane)" +
        @"|^oneAPI Level Zero|^Vulkan Run ?Time Libraries" +
        @"|^Realtek (?:High Definition Audio|PCIe|PCI-E|Ethernet|USB|Card Reader|Audio Driver)" +
        @"|^Killer Performance|^Windows Driver Package|^Npcap\b|^WinPcap\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DriverRegex();

    [GeneratedRegex(
        @"^Autodesk Genuine Service|^Mozilla Maintenance Service|^Intel Computing Improvement Program|^Google Update Helper" +
        @"|^Bonjour$|^Apple Application Support|^Apple Mobile Device Support|^Battle\.net Update Agent|^EasyAntiCheat",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BackgroundServiceRegex();

    // Generic suffix rules only: specific game titles are never hard-coded here.
    [GeneratedRegex(@"(?:Bonus Content|Soundtrack|Art ?book|Digital Extras)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BonusContentRegex();

    [GeneratedRegex(@"^\s*Steam App \d+\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SteamAppRegex();

    // "KB5034441", "{GUID}.KB2504637"
    [GeneratedRegex(@"(?:^|\.)KB\d{5,8}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KbKeyRegex();

    [GeneratedRegex(@"\(KB\d{5,8}\)|^(?:Security Update|Update|Hotfix|Service Pack \d+) for |^Definition Update for ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KbNameRegex();

    [GeneratedRegex(
        @"^Microsoft Visual C\+\+ .*(?:Redistributable|Runtime)" +
        @"|\bRedistributables?\b" +
        @"|^Microsoft (?:ASP)?\.NET\b" +
        @"|^Microsoft Windows Desktop (?:Runtime|Targeting Pack)" +
        @"|^Microsoft Edge (?:Update|WebView2 Runtime)" +
        @"|^Microsoft Update Health Tools" +
        @"|^Microsoft GameInput$" +
        @"|^Microsoft Visual Studio Installer$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RuntimeRegex();

    [GeneratedRegex(
        @"^Windows (?:SDK|Software Development Kit|App Certification Kit|Desktop Extension SDK|IoT Extension SDK|Mobile Extension SDK|Team Extension SDK|Driver Kit|Simulator)" +
        @"|^Universal CRT |^WinRT Intellisense|^Kits Configuration Installer|^MSI Development Tools|^SDK ARM" +
        @"|^Universal General MIDI DLS Extension SDK|^Application Verifier|^vs_",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SdkComponentRegex();
}
