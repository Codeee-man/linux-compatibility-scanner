using System.Security;
using LinuxCompatChecker.Core.Diagnostics;
using LinuxCompatChecker.Core.Scanning.Gog;
using LinuxCompatChecker.Core.Scanning.Registry;
using LinuxCompatChecker.Core.Scanning.Steam;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Scanning;

/// <summary>An unreadable (ACL-denied or corrupt) registry entry is skipped on its own without aborting the scan.</summary>
public sealed class ScannerIsolationTests
{
    private const string Hklm64 = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string Hklm32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string GogWow = @"SOFTWARE\WOW6432Node\GOG.com\Games";

    public static TheoryData<string> AccessFailures => new() { "unauthorized", "security", "io" };

    private static Func<Exception> Failure(string kind) => kind switch
    {
        // Messages deliberately contain identities: they must never reach the log.
        "unauthorized" => () => new UnauthorizedAccessException(@"Access to HKEY_LOCAL_MACHINE\...\jdoe-secret denied"),
        "security" => () => new SecurityException(@"Requested registry access is not allowed for CORP\jdoe"),
        _ => () => new IOException(@"The registry key C:\Users\jdoe\NTUSER.DAT is corrupt"),
    };

    private static (ScanLog Log, List<ScanLogEvent> Events) CollectingLog()
    {
        var log = new ScanLog();
        var events = new List<ScanLogEvent>();
        log.EventLogged += (_, e) => events.Add(e);
        return (log, events);
    }

    [Theory]
    [MemberData(nameof(AccessFailures))]
    public async Task Registry_scanner_skips_only_the_unreadable_entry(string kind)
    {
        var registry = new FakeRegistryReader()
            .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "Firefox", new() { ["DisplayName"] = "Mozilla Firefox", ["Publisher"] = "Mozilla" })
            .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "{Locked}", new() { ["DisplayName"] = "Locked App" })
            .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "7-Zip", new() { ["DisplayName"] = "7-Zip 24.06 (x64)" })
            .FailOn(RegistryRoot.LocalMachine, Hklm64 + @"\{Locked}", Failure(kind));
        var (log, events) = CollectingLog();

        var apps = await new WindowsRegistryScanner(registry, log).ScanAsync(CancellationToken.None);

        Assert.Equal(["7-Zip 24.06 (x64)", "Mozilla Firefox"], apps.Select(a => a.DisplayName).Order(StringComparer.Ordinal));
        var warning = Assert.Single(events, e => e.Category == ScanLogCategory.Warning);
        Assert.Equal("Windows Registry: 1 unreadable entry skipped (access denied or corrupted)", warning.Message);
        AssertNoIdentities(events);
    }

    [Fact]
    public async Task Registry_scanner_continues_when_a_whole_uninstall_root_is_denied()
    {
        var registry = new FakeRegistryReader()
            .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "Firefox", new() { ["DisplayName"] = "Mozilla Firefox" })
            .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm32, "Notepad++", new() { ["DisplayName"] = "Notepad++ (32-bit x86)" })
            .FailOn(RegistryRoot.LocalMachine, Hklm32, Failure("unauthorized"));
        var (log, events) = CollectingLog();

        var apps = await new WindowsRegistryScanner(registry, log).ScanAsync(CancellationToken.None);

        Assert.Equal(["Mozilla Firefox"], apps.Select(a => a.DisplayName));
        Assert.Contains(events, e => e.Category == ScanLogCategory.Warning && e.Message.StartsWith("Windows Registry: 1 unreadable", StringComparison.Ordinal));
        AssertNoIdentities(events);
    }

    [Fact]
    public async Task Registry_scanner_logs_no_warning_when_everything_is_readable()
    {
        var registry = new FakeRegistryReader()
            .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "Firefox", new() { ["DisplayName"] = "Mozilla Firefox" });
        var (log, events) = CollectingLog();

        await new WindowsRegistryScanner(registry, log).ScanAsync(CancellationToken.None);

        Assert.DoesNotContain(events, e => e.Category == ScanLogCategory.Warning);
    }

    [Fact]
    public async Task Registry_scanner_does_not_hide_programming_errors()
    {
        var registry = new FakeRegistryReader()
            .AddUninstallEntry(RegistryRoot.LocalMachine, Hklm64, "Broken", new() { ["DisplayName"] = "Broken" })
            .FailOn(RegistryRoot.LocalMachine, Hklm64 + @"\Broken", () => new InvalidOperationException("bug"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => new WindowsRegistryScanner(registry).ScanAsync(CancellationToken.None));
    }

    [Theory]
    [MemberData(nameof(AccessFailures))]
    public async Task Gog_scanner_skips_only_the_unreadable_game(string kind)
    {
        var registry = new FakeRegistryReader()
            .AddKey(RegistryRoot.LocalMachine, GogWow + @"\1207658924", new() { ["gameID"] = "1207658924", ["gameName"] = "Unreal Tournament 2004" })
            .AddKey(RegistryRoot.LocalMachine, GogWow + @"\1423049311", new() { ["gameID"] = "1423049311", ["gameName"] = "Cyberpunk 2077" })
            .FailOn(RegistryRoot.LocalMachine, GogWow + @"\1423049311", Failure(kind));
        var (log, events) = CollectingLog();

        var games = await new GogLibraryScanner(registry, log).ScanAsync(CancellationToken.None);

        Assert.Equal(["1207658924"], games.Select(g => g.GogGameId));
        var warning = Assert.Single(events, e => e.Category == ScanLogCategory.Warning);
        Assert.Equal("GOG: 1 unreadable registry entry skipped", warning.Message);
        AssertNoIdentities(events);
    }

    [Fact]
    public void Steam_locator_falls_back_past_denied_registry_values()
    {
        var registry = new FakeRegistryReader()
            .AddKey(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", new() { ["InstallPath"] = @"D:\Steam" })
            .FailOn(RegistryRoot.CurrentUser, @"Software\Valve\Steam", Failure("security"));
        var fileSystem = new InMemoryFileSystem().AddDirectory(@"D:\Steam");

        Assert.Equal(@"D:\Steam", SteamLocator.FindSteamRoot(registry, fileSystem));
    }

    [Fact]
    public void Steam_locator_returns_null_when_every_candidate_is_denied_or_missing()
    {
        var registry = new FakeRegistryReader()
            .FailOn(RegistryRoot.CurrentUser, @"Software\Valve\Steam", Failure("unauthorized"))
            .FailOn(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", Failure("io"))
            .FailOn(RegistryRoot.LocalMachine, @"SOFTWARE\Valve\Steam", Failure("security"));

        Assert.Null(SteamLocator.FindSteamRoot(registry, new InMemoryFileSystem()));
    }

    private static void AssertNoIdentities(IEnumerable<ScanLogEvent> events)
    {
        foreach (var message in events.Select(e => e.Message))
        {
            Assert.DoesNotContain("jdoe", message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(@"C:\", message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("HKEY_", message, StringComparison.Ordinal);
            Assert.DoesNotContain("Locked", message, StringComparison.Ordinal);
        }
    }
}
