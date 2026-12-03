using LinuxCompatChecker.Core.Scanning.Registry;

namespace LinuxCompatChecker.Tests.Scanning;

/// <summary>Real-world noise from Windows scan exports and the mandatory retention guard.</summary>
public sealed class RegistryNoiseCorpusTests
{
    private static RegistryUninstallEntry Entry(string name, string? publisher = null) =>
        new() { KeyName = "{X}", DisplayName = name, Publisher = publisher };

    [Theory]
    // A. Windows OS & Microsoft system functionality
    [InlineData("Microsoft Speech Recognition Language - TTS en-US")]
    [InlineData("Speech Recognition Language Pack cs-CZ")]
    [InlineData("Microsoft Speech Platform Runtime (Version 11)")]
    [InlineData("Kinect for Windows Speech Recognition Language Pack (en-US)")]
    [InlineData("Microsoft Windows Application Compatibility Fix Database")]
    [InlineData("Microsoft Update Health Tools")]
    [InlineData("Windows PC Health Check")]
    [InlineData("Update for Windows 10 for x64-based Systems (KB5001716)")]
    [InlineData("Microsoft Edge WebView2 Runtime")]
    [InlineData("Windows App Runtime 1.5 (x64)")]
    [InlineData("Microsoft Windows App Runtime DDLM 4000.1049.117.0-x6")]
    [InlineData("Microsoft Windows Desktop Runtime - 8.0.11 (x64)")]
    [InlineData("Microsoft GameInput")]
    [InlineData("Gaming Services")]
    [InlineData("Xbox Service")]
    [InlineData("Xbox Identity Provider")]
    [InlineData("DirectX for Managed Code")]
    [InlineData("Microsoft DirectX Redist")]
    [InlineData("OpenCL™, OpenGL®, and Vulkan® Compatibility Pack")]
    [InlineData("ODBC Driver 17 for SQL Server")]
    [InlineData("Microsoft ODBC Driver 18 for SQL Server")]
    [InlineData("Microsoft SQL Server 2012 Native Client")]
    [InlineData("MSXML 4.0 SP2 (KB954430)")]
    [InlineData("MSXML 6.0 Parser")]
    [InlineData("Microsoft Policy Platform")]
    [InlineData("Microsoft WSE 3.0")]
    [InlineData("Microsoft Visual Studio Installer")]
    [InlineData("Visual Studio Build Tools 2022")]
    [InlineData("Microsoft Visual Studio Setup Configuration")]
    // B. Hardware drivers, chipset, GPU, audio & OEM driver utilities (multilingual)
    [InlineData("NVIDIA Graphics Driver 560.94")]
    [InlineData("NVIDIA Ovladače grafiky 560.94")]
    [InlineData("NVIDIA Grafiktreiber 560.94")]
    [InlineData("NVIDIA Pilote graphique 560.94")]
    [InlineData("NVIDIA Controlador de gráficos 560.94")]
    [InlineData("NVIDIA Sterownik grafiki 560.94")]
    [InlineData("NVIDIA HD Audio Driver 1.4.0.1")]
    [InlineData("NVIDIA Ovladač zvuku HD 1.4.2.6")]
    [InlineData("NVIDIA PhysX System Software 9.23.1019")]
    [InlineData("NVIDIA Systémový software PhysX 9.23.1019")]
    [InlineData("NVIDIA USBC Driver 1.50.831.832")]
    [InlineData("NVIDIA FrameView SDK 1.4.10107.34661226")]
    [InlineData("NVIDIA Backend")]
    [InlineData("AMD Chipset Software")]
    [InlineData("AMD Install Manager")]
    [InlineData("Intel® Graphics Software & Drivers")]
    [InlineData("Intel Graphics Software")]
    [InlineData("Intel(R) Graphics Driver")]
    [InlineData("Intel® Driver & Support Assistant")]
    [InlineData("oneAPI Level Zero")]
    [InlineData("Vulkan Run Time Libraries 1.0.65.1")]
    [InlineData("Intel(R) Wireless Bluetooth(R)")]
    [InlineData("Intel Wireless Bluetooth")]
    [InlineData("Intel(R) PROSet/Wireless Software")]
    [InlineData("Intel(R) Management Engine Components")]
    [InlineData("Intel(R) Chipset Device Software")]
    [InlineData("Intel(R) Serial IO")]
    [InlineData("Intel(R) Dynamic Tuning")]
    [InlineData("Realtek High Definition Audio Driver")]
    [InlineData("Realtek PCIe GbE Family Controller Driver")]
    [InlineData("Realtek Ethernet Controller Driver")]
    [InlineData("Realtek USB 2.0 Card Reader")]
    [InlineData("Killer Performance Suite")]
    [InlineData("Windows Driver Package - Intel (iaStorAC) SCSIAdapter  (11/22/2021 17.11.0.1000)")]
    [InlineData("Npcap")]
    [InlineData("Npcap 1.79")]
    [InlineData("WinPcap 4.1.3")]
    // C. Background services, updaters & telemetry agents
    [InlineData("Autodesk Genuine Service")]
    [InlineData("Mozilla Maintenance Service")]
    [InlineData("Intel(R) Computing Improvement Program")]
    [InlineData("Intel Computing Improvement Program")]
    [InlineData("Google Update Helper")]
    [InlineData("Bonjour")]
    [InlineData("Apple Application Support (64-bit)")]
    [InlineData("Apple Mobile Device Support")]
    [InlineData("Battle.net Update Agent")]
    [InlineData("EasyAntiCheat")]
    [InlineData("EasyAntiCheat_EOS")]
    // E. Non-executable game bonus content
    [InlineData("Some Game Bonus Content")]
    [InlineData("Some Game Original Soundtrack")]
    [InlineData("Some Game Soundtrack")]
    [InlineData("Some Game Digital Artbook")]
    [InlineData("Some Game Art Book")]
    [InlineData("Some Game Digital Extras")]
    public void Real_world_noise_is_filtered(string displayName)
    {
        Assert.True(RegistryNoiseFilter.IsNoise(Entry(displayName)), displayName);
    }

    [Theory]
    // D. Browser-installed PWAs (Publisher is the browser profile/product path)
    [InlineData("Proton", @"BraveSoftware\Brave-Browser")]
    [InlineData("YouTube", @"Google\Chrome")]
    [InlineData("Outlook (PWA)", @"Microsoft\Edge")]
    [InlineData("Spotify", @"Opera Software\Opera Stable")]
    [InlineData("Discord", "Vivaldi")]
    [InlineData("Notion", @"BraveSoftware\Brave-Browser-Beta")]
    public void Browser_pwas_are_filtered_by_publisher(string displayName, string publisher)
    {
        Assert.Equal("browser-installed web app (PWA)", RegistryNoiseFilter.GetNoiseReason(Entry(displayName, publisher)));
    }

    [Theory]
    // F. Mandatory positive retention guard
    [InlineData("Microsoft Visual Studio Code", "Microsoft Corporation")]
    [InlineData("Visual Studio Community 2022", "Microsoft Corporation")]
    [InlineData("Microsoft 365 Apps for enterprise - cs-cz", "Microsoft Corporation")]
    [InlineData("Microsoft Edge", "Microsoft Corporation")]
    [InlineData("PowerShell 7-x64", "Microsoft Corporation")]
    [InlineData("Windows Terminal", "Microsoft Corporation")]
    [InlineData("Microsoft PowerToys", "Microsoft Corporation")]
    [InlineData("PowerToys (Preview) x64", "Microsoft Corporation")]
    [InlineData("Microsoft Teams", "Microsoft Corporation")]
    [InlineData("Microsoft OneDrive", "Microsoft Corporation")]
    [InlineData("NVIDIA App", "NVIDIA Corporation")]
    [InlineData("NVIDIA GeForce Experience 3.28.0.417", "NVIDIA Corporation")]
    [InlineData("Mozilla Firefox (x64 cs)", "Mozilla")]
    [InlineData("Mozilla Thunderbird (x64 en-US)", "Mozilla")]
    [InlineData("Google Chrome", "Google LLC")]
    [InlineData("AutoCAD 2025 - Czech", "Autodesk, Inc.")]
    [InlineData("Autodesk Fusion", "Autodesk, Inc.")]
    // Real browsers are never mistaken for PWAs
    [InlineData("Brave", "Brave Software Inc")]
    [InlineData("Opera Stable 115.0.5322.68", "Opera Software")]
    [InlineData("Vivaldi", "Vivaldi Technologies AS")]
    // Games and apps that merely resemble noise
    [InlineData("Cyberpunk 2077", "CD PROJEKT RED")]
    [InlineData("Wireshark 4.4.2 x64", "The Wireshark developer community")]
    [InlineData("Intel Unison", "Intel Corporation")]
    [InlineData("Xbox", "Microsoft Corporation")]
    [InlineData("Driver Installer", "Driver Installer project")]
    public void Legitimate_apps_are_retained(string displayName, string? publisher)
    {
        Assert.Null(RegistryNoiseFilter.GetNoiseReason(Entry(displayName, publisher)));
    }
}
