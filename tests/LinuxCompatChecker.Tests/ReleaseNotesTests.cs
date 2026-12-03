using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using LinuxCompatChecker.Tests.Presentation;

namespace LinuxCompatChecker.Tests;

/// <summary>
/// Changelog-driven release notes: <c>scripts/extract_changelog.py</c>, <c>scripts/release_notes.py</c>,
/// the <c>CHANGELOG.md</c> structure and the <c>build-exe.yml</c> wiring. The scripts are dependency-free Python
/// (already required by CI for schema validation) and run on any OS.
/// </summary>
public sealed partial class ReleaseNotesTests : IDisposable
{
    private const string Repo = "Codeee-man/linux-compatibility-scanner";

    private static readonly string Root = XamlDesignSystemTests.RepoRoot;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "lcc-notes-" + Guid.NewGuid().ToString("N"));

    public ReleaseNotesTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private const string SampleChangelog = """
        # Changelog

        Intro text.

        ## [Unreleased]

        ### Fixed
        - Upcoming fix.

        ## [1.2.0] - 2027-01-15

        ### Added
        - Feature one.
        - Feature two.

        ## [1.1.0] - 2026-12-24

        ### Added
        - Older feature.

        [Unreleased]: https://github.com/example/repo/compare/v1.2.0...HEAD
        [1.2.0]: https://github.com/example/repo/releases/tag/v1.2.0
        """;

    private static string ProjectVersion =>
        Regex.Match(File.ReadAllText(Path.Combine(Root, "Directory.Build.props")), "<Version>([^<]+)</Version>").Groups[1].Value;

    private static string BuildWorkflow => File.ReadAllText(Path.Combine(Root, ".github", "workflows", "build-exe.yml"));

    // ----- extract_changelog.py -------------------------------------------------------------------------------------

    [Theory]
    [InlineData("v1.2.0")]
    [InlineData("1.2.0")]
    [InlineData("V1.2.0")]
    public void Extracts_the_matching_version_section(string tag)
    {
        var result = RunScript("extract_changelog.py", tag, "--changelog", WriteChangelog(SampleChangelog));

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("### Added\n- Feature one.\n- Feature two.", result.StdOut.Trim().ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Last_section_stops_before_the_link_references()
    {
        var result = RunScript("extract_changelog.py", "v1.1.0", "--changelog", WriteChangelog(SampleChangelog));

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("### Added\n- Older feature.", result.StdOut.Trim().ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Falls_back_to_unreleased_when_the_version_is_missing()
    {
        var result = RunScript("extract_changelog.py", "v9.9.9", "--changelog", WriteChangelog(SampleChangelog));

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("### Fixed\n- Upcoming fix.", result.StdOut.Trim().ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Falls_back_to_unreleased_when_the_version_section_is_empty()
    {
        var changelog = "# Changelog\n\n## [Unreleased]\n\n- Pending.\n\n## [2.0.0] - 2027-02-01\n\n## [1.0.0]\n\n- Old.\n";

        var result = RunScript("extract_changelog.py", "v2.0.0", "--changelog", WriteChangelog(changelog));

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("- Pending.", result.StdOut.Trim());
    }

    [Fact]
    public void Fails_clearly_when_version_and_unreleased_are_empty()
    {
        var changelog = "# Changelog\n\n## [Unreleased]\n\n## [1.0.0] - 2026-01-01\n\n- Old.\n";

        var result = RunScript("extract_changelog.py", "v2.0.0", "--changelog", WriteChangelog(changelog));

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("no entries for [2.0.0]", result.StdErr, StringComparison.Ordinal);
        Assert.Contains("[Unreleased]", result.StdErr, StringComparison.Ordinal);
        Assert.Empty(result.StdOut.Trim());
    }

    // ----- CHANGELOG.md structure -----------------------------------------------------------------------------------

    [Fact]
    public void Changelog_follows_keep_a_changelog_with_unreleased_first()
    {
        var lines = File.ReadAllLines(Path.Combine(Root, "CHANGELOG.md"));
        var headers = lines.Where(l => l.StartsWith("## ", StringComparison.Ordinal)).ToList();

        Assert.Equal("# Changelog", lines[0]);
        Assert.Equal("## [Unreleased]", headers[0]);
        Assert.All(headers.Skip(1), h => Assert.Matches(@"^## \[\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?\] - \d{4}-\d{2}-\d{2}$", h));
        Assert.Contains(lines, l => l.StartsWith("[Unreleased]: https://github.com/", StringComparison.Ordinal));
    }

    [Fact]
    public void Changelog_documents_the_current_version_with_its_sections()
    {
        var changelog = File.ReadAllText(Path.Combine(Root, "CHANGELOG.md"));
        var version = Regex.Escape(ProjectVersion);
        var section = Regex.Match(changelog, $@"^## \[{version}\] - \d{{4}}-\d{{2}}-\d{{2}}\n(?<body>.*?)(?=^## |^\[)", RegexOptions.Multiline | RegexOptions.Singleline);

        Assert.True(section.Success, $"CHANGELOG.md has no dated [{ProjectVersion}] section.");
        foreach (var heading in new[] { "### Added", "### Security & Privacy", "### Packaging" })
        {
            Assert.Contains(heading, section.Groups["body"].Value, StringComparison.Ordinal);
        }

        var result = RunScript("extract_changelog.py", "v" + ProjectVersion, "--changelog", Path.Combine(Root, "CHANGELOG.md"));
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("### Packaging", result.StdOut, StringComparison.Ordinal);
    }

    // ----- release_notes.py -----------------------------------------------------------------------------------------

    private (string Dist, string SetupHash, string PortableHash) CreateDist(string version, bool corruptSums = false, bool emptyPortable = false)
    {
        var dist = Path.Combine(_directory, "dist");
        Directory.CreateDirectory(dist);
        var setup = $"LinuxCompatChecker-Setup-{version}-win-x64.exe";
        var portable = $"LinuxCompatChecker-Portable-{version}-win-x64.exe";
        File.WriteAllBytes(Path.Combine(dist, setup), Enumerable.Range(0, 3 * 1024 * 1024).Select(i => (byte)i).ToArray());
        File.WriteAllBytes(Path.Combine(dist, portable), emptyPortable ? [] : Enumerable.Range(0, 2048).Select(i => (byte)(i * 7)).ToArray());

        string Hash(string name) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(dist, name)))).ToLowerInvariant();
        var setupHash = Hash(setup);
        var portableHash = emptyPortable ? new string('0', 64) : Hash(portable);
        File.WriteAllText(
            Path.Combine(dist, "SHA256SUMS.txt"),
            $"{(corruptSums ? new string('f', 64) : setupHash)}  {setup}\n{portableHash}  {portable}\n");
        return (dist, setupHash, portableHash);
    }

    private (int ExitCode, string StdOut, string StdErr, string Notes) RunNotes(string tag, string dist, params string[] extra)
    {
        var output = Path.Combine(_directory, "release-notes.md");
        var result = RunScript(
            "release_notes.py",
            ["--tag", tag, "--repo", Repo, "--dist", dist, "--changelog", WriteChangelog(SampleChangelog), "--output", output, .. extra]);
        return (result.ExitCode, result.StdOut, result.StdErr, File.Exists(output) ? File.ReadAllText(output) : string.Empty);
    }

    [Fact]
    public void Release_notes_describe_the_app_changes_and_both_downloads()
    {
        var (dist, setupHash, portableHash) = CreateDist("1.2.0");

        var result = RunNotes("v1.2.0", dist);

        Assert.Equal(0, result.ExitCode);
        var notes = result.Notes;
        var whatItDoes = notes.IndexOf("## What this app does", StringComparison.Ordinal);
        var changes = notes.IndexOf("## What's Changed", StringComparison.Ordinal);
        var downloads = notes.IndexOf("## Downloads", StringComparison.Ordinal);
        Assert.True(whatItDoes == 0 && changes > whatItDoes && downloads > changes);

        foreach (var text in new[] { "read-only", "Steam, GOG and Epic Games", "**Full**", "**Partial**", "**Bad**", "**None**", "**Unknown**", "ProtonDB", "AreWeAntiCheatYet", "GOG catalog", "Flathub", "apps-db.json", "zero-PII" })
        {
            Assert.Contains(text, notes[..changes], StringComparison.Ordinal);
        }

        Assert.Contains("- Feature one.\n- Feature two.", notes[changes..downloads], StringComparison.Ordinal);
        Assert.DoesNotContain("Upcoming fix", notes, StringComparison.Ordinal);

        var baseUrl = $"https://github.com/{Repo}/releases/download/v1.2.0/";
        Assert.Contains($"| [LinuxCompatChecker-Setup-1.2.0-win-x64.exe]({baseUrl}LinuxCompatChecker-Setup-1.2.0-win-x64.exe) | **Setup** (installer, recommended) | 3.0 MB | `{setupHash}` |", notes, StringComparison.Ordinal);
        Assert.Contains($"| [LinuxCompatChecker-Portable-1.2.0-win-x64.exe]({baseUrl}LinuxCompatChecker-Portable-1.2.0-win-x64.exe) | **Portable** (single file, no installation) | 2.0 KB | `{portableHash}` |", notes, StringComparison.Ordinal);
        Assert.Contains($"| [SHA256SUMS.txt]({baseUrl}SHA256SUMS.txt) | Checksums |", notes, StringComparison.Ordinal);
        Assert.Contains("**Setup `.exe`**", notes, StringComparison.Ordinal);
        Assert.Contains("Start Menu shortcut", notes, StringComparison.Ordinal);
        Assert.Contains("**Portable `.exe`**", notes, StringComparison.Ordinal);
        Assert.Contains("not Authenticode-signed", notes, StringComparison.Ordinal);
        Assert.Contains("SmartScreen", notes, StringComparison.Ordinal);
    }

    [Fact]
    public void Signed_builds_omit_the_unsigned_notice()
    {
        var (dist, _, _) = CreateDist("1.2.0");

        var result = RunNotes("v1.2.0", dist, "--signed");

        Assert.Equal(0, result.ExitCode);
        Assert.DoesNotContain("not Authenticode-signed", result.Notes, StringComparison.Ordinal);
    }

    [Fact]
    public void Release_notes_fall_back_to_unreleased_for_a_new_tag()
    {
        var (dist, _, _) = CreateDist("1.3.0");

        var result = RunNotes("v1.3.0", dist);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("- Upcoming fix.", result.Notes, StringComparison.Ordinal);
        Assert.Contains("(section *Unreleased*)", result.Notes, StringComparison.Ordinal);
    }

    [Fact]
    public void Release_notes_fail_when_an_asset_is_missing_or_empty()
    {
        var (dist, _, _) = CreateDist("1.2.0", emptyPortable: true);

        var result = RunNotes("v1.2.0", dist);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("Release asset missing or empty: LinuxCompatChecker-Portable-1.2.0-win-x64.exe", result.StdErr, StringComparison.Ordinal);

        CreateDist("1.2.0"); // valid executables again, then remove the checksums
        File.Delete(Path.Combine(dist, "SHA256SUMS.txt"));
        var missingSums = RunNotes("v1.2.0", dist);
        Assert.Equal(1, missingSums.ExitCode);
        Assert.Contains("Release asset missing or empty: SHA256SUMS.txt", missingSums.StdErr, StringComparison.Ordinal);
    }

    [Fact]
    public void Release_notes_fail_when_checksums_do_not_match()
    {
        var (dist, _, _) = CreateDist("1.2.0", corruptSums: true);

        var result = RunNotes("v1.2.0", dist);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("SHA256SUMS.txt does not match LinuxCompatChecker-Setup-1.2.0-win-x64.exe", result.StdErr, StringComparison.Ordinal);
    }

    // ----- build-exe.yml wiring -------------------------------------------------------------------------------------

    [Fact]
    public void Workflow_verifies_assets_generates_notes_and_updates_the_release_in_order()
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
            At("- name: Generate SHA256SUMS.txt"),
            At("- name: Verify release assets"),
            At("- name: Generate release notes"),
            At("- name: Upload workflow artifacts"),
            At("- name: Attach files to the GitHub Release"),
            At("- name: Update the GitHub Release notes"),
        };
        Assert.Equal(order.Order(), order);
    }

    [Fact]
    public void Workflow_fails_on_missing_or_empty_assets()
    {
        var workflow = BuildWorkflow;
        var step = workflow[workflow.IndexOf("- name: Verify release assets", StringComparison.Ordinal)..workflow.IndexOf("- name: Generate release notes", StringComparison.Ordinal)];

        Assert.Contains("\"dist/LinuxCompatChecker-Setup-$env:VERSION-win-x64.exe\"", step, StringComparison.Ordinal);
        Assert.Contains("\"dist/LinuxCompatChecker-Portable-$env:VERSION-win-x64.exe\"", step, StringComparison.Ordinal);
        Assert.Contains("\"dist/SHA256SUMS.txt\"", step, StringComparison.Ordinal);
        Assert.Contains("throw \"Release asset missing: $asset\"", step, StringComparison.Ordinal);
        Assert.Contains("throw \"Release asset is empty: $asset\"", step, StringComparison.Ordinal);
    }

    [Fact]
    public void Workflow_builds_notes_from_the_changelog_and_edits_the_published_release()
    {
        var workflow = BuildWorkflow;
        var generate = workflow[workflow.IndexOf("- name: Generate release notes", StringComparison.Ordinal)..workflow.IndexOf("- name: Upload workflow artifacts", StringComparison.Ordinal)];
        var edit = workflow[workflow.IndexOf("- name: Update the GitHub Release notes", StringComparison.Ordinal)..];

        Assert.Contains("'scripts/release_notes.py', '--tag', $tag", generate, StringComparison.Ordinal);
        Assert.Contains("'--changelog', 'CHANGELOG.md', '--output', 'release-notes.md'", generate, StringComparison.Ordinal);
        Assert.Contains("Get-AuthenticodeSignature", generate, StringComparison.Ordinal);
        Assert.Contains("'--signed'", generate, StringComparison.Ordinal);
        Assert.Contains("GITHUB_STEP_SUMMARY", generate, StringComparison.Ordinal);
        Assert.DoesNotContain("if:", generate, StringComparison.Ordinal); // also runs as a dry run on workflow_dispatch

        Assert.Contains("if: github.event_name == 'release'", edit, StringComparison.Ordinal);
        Assert.Contains("gh release edit \"$env:RELEASE_TAG\" --notes-file release-notes.md", edit, StringComparison.Ordinal);
        Assert.Contains("RELEASE_TAG: ${{ github.event.release.tag_name }}", edit, StringComparison.Ordinal);
        Assert.Contains("contents: write", workflow, StringComparison.Ordinal);
        Assert.Contains("            release-notes.md", workflow, StringComparison.Ordinal); // dry-run artifact
        Assert.Contains("extract_changelog.py", File.ReadAllText(Path.Combine(Root, "scripts", "release_notes.py")), StringComparison.Ordinal);
    }

    // ----- helpers --------------------------------------------------------------------------------------------------

    private string WriteChangelog(string content)
    {
        var path = Path.Combine(_directory, "CHANGELOG-" + Guid.NewGuid().ToString("N") + ".md");
        File.WriteAllText(path, content.ReplaceLineEndings("\n"));
        return path;
    }

    private static (int ExitCode, string StdOut, string StdErr) RunScript(string script, params string[] args)
    {
        var python = FindPython() ?? throw new InvalidOperationException("Python 3 is required to test the release scripts (python3 or python on PATH).");
        var info = new ProcessStartInfo(python)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = Root,
        };
        info.ArgumentList.Add(Path.Combine(Root, "scripts", script));
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        info.Environment["PYTHONIOENCODING"] = "utf-8";
        info.Environment["PYTHONDONTWRITEBYTECODE"] = "1";
        using var process = Process.Start(info)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        Assert.True(process.WaitForExit(60_000), $"{script} timed out");
        return (process.ExitCode, stdout.Result, stderr.Result);
    }

    private static string? FindPython()
    {
        foreach (var candidate in new[] { "python3", "python" })
        {
            try
            {
                using var probe = Process.Start(new ProcessStartInfo(candidate, "--version")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                });
                if (probe is not null && probe.WaitForExit(10_000) && probe.ExitCode == 0)
                {
                    return candidate;
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // not on PATH; try the next name
            }
        }

        return null;
    }
}
