using System.Reflection;
using System.Text.RegularExpressions;
using LinuxCompatChecker.Tests.Presentation;

namespace LinuxCompatChecker.Tests;

/// <summary>Guards the release-only packaging pipeline, publish profiles, the Inno Setup script and the manifest.</summary>
public sealed class DistributionTests
{
    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([XamlDesignSystemTests.RepoRoot, .. parts]));

    private static string BuildWorkflow => Read(".github", "workflows", "build-exe.yml");

    private static string Installer => Read("installer", "LinuxCompatChecker.iss");

    private static string ProjectVersion =>
        Regex.Match(Read("Directory.Build.props"), "<Version>([^<]+)</Version>").Groups[1].Value;

    // ----- build-exe.yml ---------------------------------------------------------------------------------------------

    [Fact]
    public void Build_exe_runs_only_on_published_releases_and_manual_dispatch()
    {
        var on = BuildWorkflow[BuildWorkflow.IndexOf("\non:", StringComparison.Ordinal)..BuildWorkflow.IndexOf("\npermissions:", StringComparison.Ordinal)];

        Assert.Contains("release:", on, StringComparison.Ordinal);
        Assert.Contains("types: [published]", on, StringComparison.Ordinal);
        Assert.Contains("workflow_dispatch:", on, StringComparison.Ordinal);
        Assert.DoesNotContain("push:", on, StringComparison.Ordinal);
        Assert.DoesNotContain("branches:", on, StringComparison.Ordinal);
        Assert.DoesNotContain("pull_request", on, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_exe_runs_steps_in_the_required_order()
    {
        var workflow = BuildWorkflow;
        int At(string marker)
        {
            var index = workflow.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(index > 0, $"Missing workflow step: {marker}");
            return index;
        }

        var order = new[]
        {
            At("dotnet test"),
            At("check-jsonschema --schemafile data/apps-db.schema.json data/apps-db.json"),
            At("-p:PublishSingleFile=false"),
            At("./installer/sign.ps1 -Path publish/installer/LinuxCompatChecker.exe"),
            At("& $env:ISCC @isccArgs installer\\LinuxCompatChecker.iss"),
            At("-p:PublishSingleFile=true"),
            At("./installer/sign.ps1 -Path \"dist/LinuxCompatChecker-Portable-$env:VERSION-win-x64.exe\""),
            At("Verify PE metadata"),
            At("'/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'"),
            At("SHA256SUMS.txt"),
            At("gh release upload"),
        };

        Assert.Equal(order.Order(), order);
    }

    [Fact]
    public void Build_exe_publishes_readytorun_installer_payload_and_uncompressed_single_file_portable_exe()
    {
        var workflow = BuildWorkflow;

        Assert.Contains("-r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishReadyToRun=true -p:DebugType=none", workflow, StringComparison.Ordinal);
        Assert.Contains("-r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -p:PublishReadyToRun=true -p:DebugType=none", workflow, StringComparison.Ordinal);
        Assert.Contains("LinuxCompatChecker-Setup-$env:VERSION-win-x64.exe", workflow, StringComparison.Ordinal);
        Assert.Contains("LinuxCompatChecker-Portable-$env:VERSION-win-x64.exe", workflow, StringComparison.Ordinal);
        Assert.Contains(@"""/DMyAppVersion=$env:VERSION""", workflow, StringComparison.Ordinal);
        Assert.Contains(@"""/DMyAppNumericVersion=$env:NUMERIC_VERSION""", workflow, StringComparison.Ordinal);
        Assert.Contains("choco install innosetup", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_exe_no_longer_builds_msi_or_zip_packages()
    {
        var workflow = BuildWorkflow;

        foreach (var removed in new[] { "wix", ".msi", "msiexec", ".zip", "ZipFile" })
        {
            Assert.DoesNotContain(removed, workflow, StringComparison.OrdinalIgnoreCase);
        }

        Assert.False(File.Exists(Path.Combine(XamlDesignSystemTests.RepoRoot, "installer", "LinuxCompatChecker.wxs")));
    }

    [Fact]
    public void Build_exe_signs_only_when_both_secrets_are_configured()
    {
        var workflow = BuildWorkflow;

        // Payload exe, Inno Setup (engine + uninstaller + Setup exe) and the portable exe.
        Assert.Equal(3, Regex.Matches(workflow, @"WINDOWS_PFX_BASE64: \$\{\{ secrets\.WINDOWS_PFX_BASE64 \}\}").Count);
        Assert.Equal(3, Regex.Matches(workflow, @"WINDOWS_PFX_PASSWORD: \$\{\{ secrets\.WINDOWS_PFX_PASSWORD \}\}").Count);
        Assert.Contains("if ($env:WINDOWS_PFX_BASE64 -or $env:WINDOWS_PFX_PASSWORD)", workflow, StringComparison.Ordinal);
        Assert.Contains("$isccArgs += '/DEnableSigning'", workflow, StringComparison.Ordinal);
        Assert.Contains("'/Slccsign=pwsh -NoProfile -NonInteractive -File $q' + $signScript + '$q -Path $f'", workflow, StringComparison.Ordinal);

        var script = Read("installer", "sign.ps1");
        Assert.Contains("$env:WINDOWS_PFX_BASE64", script, StringComparison.Ordinal);
        Assert.Contains("$env:WINDOWS_PFX_PASSWORD", script, StringComparison.Ordinal);
        Assert.Contains("continuing unsigned", script, StringComparison.Ordinal);
        Assert.Contains("exit 0", script, StringComparison.Ordinal);
        Assert.Contains("set BOTH WINDOWS_PFX_BASE64 and WINDOWS_PFX_PASSWORD", script, StringComparison.Ordinal);
        Assert.Contains(@"-replace '\s', ''", script, StringComparison.Ordinal);
        Assert.Contains(@"Windows Kits\10\bin", script, StringComparison.Ordinal);
        Assert.Contains("Sort-Object { [version]$_.Directory.Parent.Name } -Descending", script, StringComparison.Ordinal);
        Assert.Contains("sign /fd SHA256", script, StringComparison.Ordinal);
        Assert.Contains("/tr $TimestampUrl /td SHA256", script, StringComparison.Ordinal);
        Assert.Contains("verify /pa", script, StringComparison.Ordinal);
        Assert.Contains("$ErrorActionPreference = 'Stop'", script, StringComparison.Ordinal);
        Assert.Contains("throw \"Code signing failed", script, StringComparison.Ordinal);
        Assert.Contains("Remove-Item -LiteralPath $pfxPath -Force", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_exe_verifies_pe_metadata_of_the_built_executables()
    {
        var workflow = BuildWorkflow;
        var step = workflow[workflow.IndexOf("Verify PE metadata", StringComparison.Ordinal)..workflow.IndexOf("Smoke test Setup exe", StringComparison.Ordinal)];

        Assert.Contains("\"dist/LinuxCompatChecker-Setup-$env:VERSION-win-x64.exe\"", step, StringComparison.Ordinal);
        Assert.Contains("\"dist/LinuxCompatChecker-Portable-$env:VERSION-win-x64.exe\"", step, StringComparison.Ordinal);
        Assert.Contains("$product -ne 'Linux Compat Checker'", step, StringComparison.Ordinal);
        Assert.Contains("$company -ne 'Linux Compat Checker contributors'", step, StringComparison.Ordinal);
        Assert.Contains("$fileVersion.StartsWith($env:NUMERIC_VERSION)", step, StringComparison.Ordinal);
        Assert.Contains("\"$($info.ProductName)\".Trim()", step, StringComparison.Ordinal);
        Assert.Contains("throw", step, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_exe_smoke_tests_a_silent_per_user_install_and_uninstall()
    {
        var workflow = BuildWorkflow;

        Assert.Contains("Start-Process $setup -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'", workflow, StringComparison.Ordinal);
        Assert.Contains("Start-Process $uninstaller -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART')", workflow, StringComparison.Ordinal);
        Assert.Contains("Join-Path $installDir 'unins000.exe'", workflow, StringComparison.Ordinal);
        Assert.Contains(@"Join-Path $env:LOCALAPPDATA 'Programs\LinuxCompatChecker'", workflow, StringComparison.Ordinal);
        Assert.Contains("'Linux Compat Checker.lnk'", workflow, StringComparison.Ordinal);
        Assert.Contains("if (-not (Test-Path $exe))", workflow, StringComparison.Ordinal);
        Assert.Contains("if (-not (Test-Path $shortcut))", workflow, StringComparison.Ordinal);
        Assert.Contains("if (Test-Path $exe) { throw", workflow, StringComparison.Ordinal);
        Assert.Contains("if (Test-Path $installDir) { throw", workflow, StringComparison.Ordinal);
        Assert.Contains("if (Test-Path $shortcut) { throw", workflow, StringComparison.Ordinal);
        Assert.Contains("$install.ExitCode -ne 0", workflow, StringComparison.Ordinal);
        Assert.Contains("$uninstall.ExitCode -ne 0", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_exe_checksums_both_executables_and_attaches_them_to_the_release()
    {
        var workflow = BuildWorkflow;
        var sums = workflow[workflow.IndexOf("Generate SHA256SUMS.txt", StringComparison.Ordinal)..workflow.IndexOf("Upload workflow artifacts", StringComparison.Ordinal)];

        Assert.Contains("\"LinuxCompatChecker-Setup-$env:VERSION-win-x64.exe\"", sums, StringComparison.Ordinal);
        Assert.Contains("\"LinuxCompatChecker-Portable-$env:VERSION-win-x64.exe\"", sums, StringComparison.Ordinal);
        Assert.Contains("gh release upload", workflow, StringComparison.Ordinal);
        Assert.Contains("--clobber", workflow, StringComparison.Ordinal);
        Assert.Contains("if: github.event_name == 'release'", workflow, StringComparison.Ordinal);
        Assert.Contains("if: github.event_name == 'workflow_dispatch'", workflow, StringComparison.Ordinal);
        Assert.Contains("dist/LinuxCompatChecker-Setup-*-win-x64.exe", workflow, StringComparison.Ordinal);
        Assert.Contains("dist/LinuxCompatChecker-Portable-*-win-x64.exe", workflow, StringComparison.Ordinal);
        Assert.Contains("contents: write", workflow, StringComparison.Ordinal);
        Assert.Contains("github.event.release.tag_name", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void Ci_still_builds_tests_and_validates_on_prs_and_dev()
    {
        var ci = Read(".github", "workflows", "ci.yml");

        Assert.Contains("pull_request:", ci, StringComparison.Ordinal);
        Assert.Contains("branches: [main]", ci, StringComparison.Ordinal);
        Assert.Contains("branches: [dev]", ci, StringComparison.Ordinal);
        Assert.Contains("dotnet test", ci, StringComparison.Ordinal);
        Assert.Contains("check-jsonschema", ci, StringComparison.Ordinal);
        Assert.DoesNotContain("dotnet publish", ci, StringComparison.Ordinal);
        Assert.DoesNotContain("iscc", ci, StringComparison.OrdinalIgnoreCase);
    }

    // ----- installer/LinuxCompatChecker.iss ------------------------------------------------------------------------

    [Fact]
    public void Installer_is_per_user_without_uac_and_versioned_from_the_command_line()
    {
        var iss = Installer;

        Assert.Contains("PrivilegesRequired=lowest", iss, StringComparison.Ordinal);
        Assert.Contains(@"DefaultDirName={autopf}\LinuxCompatChecker", iss, StringComparison.Ordinal);
        Assert.Contains("#ifndef MyAppVersion", iss, StringComparison.Ordinal);
        Assert.Contains("#ifndef MyAppNumericVersion", iss, StringComparison.Ordinal);
        Assert.Contains("AppVersion={#MyAppVersion}", iss, StringComparison.Ordinal);
        Assert.Contains("OutputBaseFilename=LinuxCompatChecker-Setup-{#MyAppVersion}-win-x64", iss, StringComparison.Ordinal);
        Assert.Contains("AppId={{12ADDCF9-2F7F-438F-AD3B-1F0D6AF840C4}", iss, StringComparison.Ordinal); // must never change
    }

    [Fact]
    public void Installer_has_uninstaller_shortcuts_and_optional_launch()
    {
        var iss = Installer;

        Assert.Contains("UninstallDisplayName={#MyAppName}", iss, StringComparison.Ordinal);
        Assert.Contains(@"Name: ""{autoprograms}\{#MyAppName}""", iss, StringComparison.Ordinal);
        Assert.Contains(@"Name: ""desktopicon""", iss, StringComparison.Ordinal);
        Assert.Contains("Flags: unchecked", iss, StringComparison.Ordinal);
        Assert.Contains("Flags: nowait postinstall skipifsilent", iss, StringComparison.Ordinal);
        Assert.Contains(@"Source: ""{#PayloadDir}\*""", iss, StringComparison.Ordinal);
    }

    [Fact]
    public void Installer_signs_only_when_signing_is_enabled()
    {
        var iss = Installer;
        var block = Regex.Match(iss, @"#ifdef EnableSigning\s*\r?\n(?<body>.*?)#endif", RegexOptions.Singleline);

        Assert.True(block.Success);
        Assert.Contains("SignTool=lccsign", block.Groups["body"].Value, StringComparison.Ordinal);
        Assert.Contains("SignedUninstaller=yes", block.Groups["body"].Value, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(iss, @"^SignTool=", RegexOptions.Multiline));
    }

    [Fact]
    public void Installer_carries_version_metadata()
    {
        var iss = Installer;

        Assert.Contains("VersionInfoVersion={#MyAppNumericVersion}", iss, StringComparison.Ordinal);
        Assert.Contains("VersionInfoCompany={#MyAppPublisher}", iss, StringComparison.Ordinal);
        Assert.Contains("VersionInfoProductName={#MyAppName}", iss, StringComparison.Ordinal);
        Assert.Contains("VersionInfoCopyright={#MyAppCopyright}", iss, StringComparison.Ordinal);
        Assert.Contains(@"#define MyAppPublisher ""Linux Compat Checker contributors""", iss, StringComparison.Ordinal);

        var copyright = Regex.Match(Read("Directory.Build.props"), "<Copyright>([^<]+)</Copyright>").Groups[1].Value;
        Assert.Contains($@"#define MyAppCopyright ""{copyright}""", iss, StringComparison.Ordinal);
    }

    [Fact]
    public void Installer_does_not_modify_the_system_beyond_its_own_files()
    {
        var iss = Installer;

        foreach (var forbidden in new[] { "[Registry]", "[Code]", "ChangesEnvironment", "ChangesAssociations", "Root: HKLM", "Root: HKCU", "{sys}", "{win}", "PrivilegesRequired=admin" })
        {
            Assert.DoesNotContain(forbidden, iss, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Installer_version_default_matches_the_project_version()
    {
        Assert.Equal("0.7.0", ProjectVersion);
        Assert.Contains($@"#define MyAppVersion ""{ProjectVersion}""", Installer, StringComparison.Ordinal);
    }

    // ----- Publish profiles, manifest, PE metadata ------------------------------------------------------------------

    [Theory]
    [InlineData("portable-win-x64.pubxml", "<PublishSingleFile>true</PublishSingleFile>", "<EnableCompressionInSingleFile>false</EnableCompressionInSingleFile>")]
    [InlineData("installer-win-x64.pubxml", "<PublishSingleFile>false</PublishSingleFile>", "<SelfContained>true</SelfContained>")]
    public void Publish_profiles_use_readytorun(string profile, string expected1, string expected2)
    {
        var xml = Read("src", "LinuxCompatChecker.App", "Properties", "PublishProfiles", profile);

        Assert.Contains("<PublishReadyToRun>true</PublishReadyToRun>", xml, StringComparison.Ordinal);
        Assert.Contains("<RuntimeIdentifier>win-x64</RuntimeIdentifier>", xml, StringComparison.Ordinal);
        Assert.Contains(expected1, xml, StringComparison.Ordinal);
        Assert.Contains(expected2, xml, StringComparison.Ordinal);
    }

    [Fact]
    public void App_manifest_runs_as_invoker_without_ui_access()
    {
        var manifest = Read("src", "LinuxCompatChecker.App", "app.manifest");

        Assert.Contains(@"level=""asInvoker""", manifest, StringComparison.Ordinal);
        Assert.Contains(@"uiAccess=""false""", manifest, StringComparison.Ordinal);
        Assert.DoesNotContain("requireAdministrator", manifest, StringComparison.Ordinal);
        Assert.DoesNotContain("highestAvailable", manifest, StringComparison.Ordinal);
        Assert.Contains("<ApplicationManifest>app.manifest</ApplicationManifest>", Read("src", "LinuxCompatChecker.App", "LinuxCompatChecker.App.csproj"), StringComparison.Ordinal);
    }

    [Fact]
    public void Executable_carries_pe_version_metadata()
    {
        var app = Read("src", "LinuxCompatChecker.App", "LinuxCompatChecker.App.csproj");
        Assert.Contains("<AssemblyTitle>Linux Compat Checker</AssemblyTitle>", app, StringComparison.Ordinal);
        Assert.Contains("<Description>", app, StringComparison.Ordinal);

        // Shared metadata from Directory.Build.props is compiled into every assembly (including the exe).
        var core = typeof(Core.Models.CompatibilityStatus).Assembly;
        Assert.Equal("Linux Compat Checker", core.GetCustomAttribute<AssemblyProductAttribute>()?.Product);
        Assert.Equal("Linux Compat Checker contributors", core.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company);
        Assert.StartsWith("Copyright", core.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright, StringComparison.Ordinal);
        Assert.Equal($"{ProjectVersion}.0", core.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version);
        Assert.Equal(ProjectVersion, core.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
    }
}
