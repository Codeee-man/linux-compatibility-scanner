using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.Scanning;
using LinuxCompatChecker.Core.Scanning.Registry;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Scanning;

public sealed class WindowsRegistryScannerTests
{
    private const string Hklm64 = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string Hklm32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string Hkcu = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private static Dictionary<string, object> Values(string? displayName, params (string Name, object Value)[] extra)
    {
        var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        if (displayName is not null)
        {
            values["DisplayName"] = displayName;
        }

        foreach (var (name, value) in extra)
        {
            values[name] = value;
        }

        return values;
    }

    private static FakeRegistryReader RealisticRegistry() => new FakeRegistryReader()
        // User-facing applications
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "Google Chrome", Values("Google Chrome", ("Publisher", "Google LLC"), ("DisplayVersion", "125.0.6422.142"), ("InstallLocation", @"C:\Program Files\Google\Chrome\Application")))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "7-Zip", Values("7-Zip 24.06 (x64)", ("Publisher", "Igor Pavlov")))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm32, "Notepad++", Values("Notepad++ (32-bit x86)", ("Publisher", "Notepad++ Team")))
        .AddUninstallEntry(RegistryRoot.CurrentUser, Hkcu, "Discord", Values("Discord", ("Publisher", "Discord Inc."), ("UninstallString", @"C:\Users\jdoe\AppData\Local\Discord\Update.exe --uninstall")))
        // Noise
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{NoName}", Values(null, ("Publisher", "Nobody")))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{Blank}", Values("   "))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{Hidden}", Values("Python 3.12.1 Core Interpreter (64-bit)", ("SystemComponent", 1)))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{Child}", Values("Some Product Language Pack", ("ParentKeyName", "SomeProduct")))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{Update}", Values("Update for Microsoft Office 2016 (KB4484103) 64-Bit Edition", ("ReleaseType", "Update")))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{SecUpdate}", Values("Some Security Fix", ("ReleaseType", "Security Update")))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{Hotfix}", Values("Some Hotfix", ("ReleaseType", "Hotfix")))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "KB5034441", Values("Windows Recovery Update"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{90160000-0011-0000-1000-0000000FF1CE}.KB2504637", Values("Office Patch"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{VC2022x64}", Values("Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.38.33135"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm32, "{VC2010x86}", Values("Microsoft Visual C++ 2010  x86 Redistributable - 10.0.40219"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{VCMin}", Values("Microsoft Visual C++ 2022 X64 Minimum Runtime - 14.38.33135"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{DotNetRt}", Values("Microsoft .NET Runtime - 8.0.6 (x64)"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{DotNetDesktop}", Values("Microsoft Windows Desktop Runtime - 8.0.6 (x64)"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{DotNetSdk}", Values("Microsoft .NET SDK 8.0.301 (x64)"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{DotNetTp}", Values("Microsoft .NET Framework 4.8.1 Targeting Pack"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{AspNet}", Values("Microsoft ASP.NET Core 8.0.6 - Shared Framework (x64)"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{WinSdk}", Values("Windows SDK AddOn"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{WinSdk2}", Values("Windows Software Development Kit - Windows 10.0.22621.2428"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{Ucrt}", Values("Universal CRT Tools x64"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{VsComp}", Values("vs_CoreEditorFonts"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{WebView2}", Values("Microsoft Edge WebView2 Runtime"))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "Steam App 570", Values("Dota 2", ("Publisher", "Valve")))
        .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm32, "Steam App 730", Values("Counter-Strike 2"));

    [Fact]
    public async Task Keeps_user_applications_from_all_three_uninstall_keys()
    {
        var apps = await new WindowsRegistryScanner(RealisticRegistry()).ScanAsync(CancellationToken.None);

        Assert.Equal(
            ["7-Zip 24.06 (x64)", "Discord", "Google Chrome", "Notepad++ (32-bit x86)"],
            apps.Select(a => a.DisplayName).Order(StringComparer.Ordinal));
        Assert.All(apps, a =>
        {
            Assert.Equal(ScanSource.WindowsRegistry, a.Source);
            Assert.Equal(AppItemType.Application, a.Type);
            Assert.Null(a.SteamAppId);
        });
    }

    [Fact]
    public async Task Captures_publisher_and_version()
    {
        var apps = await new WindowsRegistryScanner(RealisticRegistry()).ScanAsync(CancellationToken.None);
        var chrome = Assert.Single(apps, a => a.DisplayName == "Google Chrome");

        Assert.Equal("Google LLC", chrome.Publisher);
        Assert.Equal("125.0.6422.142", chrome.Version);
    }

    [Fact]
    public async Task Never_reads_install_location_or_uninstall_string()
    {
        var registry = RealisticRegistry();
        await new WindowsRegistryScanner(registry).ScanAsync(CancellationToken.None);

        Assert.DoesNotContain(registry.ReadValueNames, n => n.Contains("Install", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(registry.ReadValueNames, n => n.Contains("Uninstall", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(registry.ReadValueNames, n => n.Contains("Path", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Logs_counts_without_paths()
    {
        var log = new ScanLog();
        var events = new List<ScanLogEvent>();
        log.EventLogged += (_, e) => events.Add(e);

        await new WindowsRegistryScanner(RealisticRegistry(), log).ScanAsync(CancellationToken.None);

        var entry = Assert.Single(events);
        Assert.Contains("4 application(s)", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(":\\", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Empty_registry_yields_no_results()
    {
        Assert.Empty(await new WindowsRegistryScanner(new FakeRegistryReader()).ScanAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Honors_cancellation()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new WindowsRegistryScanner(RealisticRegistry()).ScanAsync(cts.Token));
    }

    [Theory]
    [InlineData("SystemComponent", 1, true)]
    [InlineData("SystemComponent", 0, false)]
    [InlineData("SystemComponent", "1", true)]
    public void SystemComponent_value_formats_are_handled(string name, object value, bool expectedNoise)
    {
        var registry = new FakeRegistryReader().AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "X", Values("Some App", (name, value)));
        var entry = WindowsRegistryScanner.ReadEntry(registry, RegistryRoot.LocalMachine, Hklm64, "X");

        Assert.Equal(expectedNoise, RegistryNoiseFilter.IsNoise(entry));
    }

    [Theory]
    [InlineData("Microsoft Visual C++ 2013 Redistributable (x64) - 12.0.40664")]
    [InlineData("Microsoft Visual C++ 2015-2022 Redistributable (x86) - 14.38.33135")]
    [InlineData("Microsoft Visual C++ 2022 X86 Additional Runtime - 14.38.33135")]
    [InlineData("Microsoft .NET Host - 8.0.6 (x64)")]
    [InlineData("Microsoft .NET Host FX Resolver - 8.0.6 (x64)")]
    [InlineData("Microsoft .NET AppHost Pack - 8.0.6 (x64)")]
    [InlineData("Microsoft Windows Desktop Targeting Pack - 8.0.6 (x64)")]
    [InlineData("Microsoft XNA Framework Redistributable 4.0 Refresh")]
    [InlineData("Microsoft Update Health Tools")]
    [InlineData("Security Update for Microsoft Excel 2016 (KB5002467) 64-Bit Edition")]
    [InlineData("Hotfix for Microsoft Visual Studio 2010")]
    [InlineData("Windows App Certification Kit Native Components")]
    [InlineData("WinRT Intellisense Desktop - en-us")]
    [InlineData("Kits Configuration Installer")]
    [InlineData("Steam App 1172470")]
    public void Runtime_sdk_and_update_names_are_noise(string displayName)
    {
        Assert.True(RegistryNoiseFilter.IsNoise(new RegistryUninstallEntry { KeyName = "{X}", DisplayName = displayName }), displayName);
    }

    [Theory]
    [InlineData("Microsoft Visual Studio Code")]
    [InlineData("Microsoft Edge")]
    [InlineData("Microsoft Teams")]
    [InlineData("Microsoft 365 Apps for enterprise - en-us")]
    [InlineData("Python 3.12.3 (64-bit)")]
    [InlineData("Node.js")]
    [InlineData("Visual Studio Community 2022")]
    [InlineData("Steam")]
    [InlineData("NVIDIA App 10.0.1.253")]
    [InlineData("Microsoft Visual C++ Compiler Explorer")]
    public void User_facing_names_are_not_noise(string displayName)
    {
        Assert.False(RegistryNoiseFilter.IsNoise(new RegistryUninstallEntry { KeyName = "{X}", DisplayName = displayName }), displayName);
    }
}
