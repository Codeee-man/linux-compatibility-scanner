using System.Text.RegularExpressions;
using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Compatibility.External;
using LinuxCompatChecker.Tests.Presentation;

namespace LinuxCompatChecker.Tests;

/// <summary>Release and privacy guards for the public repository: network surface, secrets, docs and changelog.</summary>
public sealed partial class RepositoryAuditTests
{
    private static readonly string Root = XamlDesignSystemTests.RepoRoot;

    private static readonly string[] Endpoints =
    [
        "https://www.protondb.com/api/v1/reports/summaries/",
        "https://api.gog.com/products/",
        "https://raw.githubusercontent.com/AreWeAntiCheatYet/AreWeAntiCheatYet/master/games.json",
        "https://dl.flathub.org/repo/appstream/x86_64/appstream.xml.gz",
    ];

    private static IEnumerable<string> RepositoryFiles() =>
        Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(Path.GetRelativePath(Root, f), @"(^|[\\/])(\.git|bin|obj|publish|dist|TestResults)([\\/]|$)"));

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Root, .. parts]));

    [Fact]
    public void Only_the_four_documented_clients_make_http_requests()
    {
        var callers = Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj)[\\/]"))
            .Where(f => HttpCallRegex().IsMatch(File.ReadAllText(f)))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal);

        Assert.Equal(["AntiCheatClient.cs", "FlathubAppStreamClient.cs", "GogCatalogClient.cs", "ProtonDbClient.cs"], callers);
    }

    [Fact]
    public void Clients_target_exactly_the_documented_endpoints()
    {
        Assert.Equal(Endpoints[2], AntiCheatClient.DatasetUri.AbsoluteUri);
        Assert.Equal(Endpoints[3], FlathubAppStreamClient.CatalogUri.AbsoluteUri);
        Assert.Contains(Endpoints[0], Read("src", "LinuxCompatChecker.Core", "Compatibility", "ProtonDbClient.cs"), StringComparison.Ordinal);
        Assert.Contains(Endpoints[1], Read("src", "LinuxCompatChecker.Core", "Compatibility", "GogCatalogClient.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void Readme_and_project_rules_list_the_four_endpoints()
    {
        foreach (var doc in new[] { Read("README.md"), Read("CLAUDE.md") })
        {
            foreach (var endpoint in Endpoints)
            {
                Assert.Contains(endpoint, doc, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void No_signing_material_or_secrets_are_tracked()
    {
        var forbidden = RepositoryFiles()
            .Where(f => Regex.IsMatch(f, @"\.(pfx|p12|snk|key|pem)$|(^|[\\/])\.env(\.|$)", RegexOptions.IgnoreCase))
            .ToList();

        Assert.Empty(forbidden);

        foreach (var file in RepositoryFiles().Where(f => Regex.IsMatch(f, @"\.(cs|json|ya?ml|md|iss|ps1|xaml|props|csproj|pubxml)$")))
        {
            var text = File.ReadAllText(file);
            Assert.False(SecretRegex().IsMatch(text), $"Possible secret in {Path.GetRelativePath(Root, file)}");
        }
    }

    [Fact]
    public void Changelog_documents_the_current_version()
    {
        var version = Regex.Match(Read("Directory.Build.props"), "<Version>([^<]+)</Version>").Groups[1].Value;
        var changelog = Read("CHANGELOG.md");

        Assert.Contains($"## [{version}]", changelog, StringComparison.Ordinal);
        Assert.Contains($"[{version}]: https://github.com/", changelog, StringComparison.Ordinal);
    }

    [Fact]
    public void Licenses_cover_the_bundled_font_and_runtime()
    {
        Assert.StartsWith("MIT License", Read("LICENSE"), StringComparison.Ordinal);
        Assert.Contains("SIL OPEN FONT LICENSE Version 1.1", Read("src", "LinuxCompatChecker.App", "Assets", "Fonts", "OFL.txt"), StringComparison.Ordinal);

        var notices = Read("THIRD-PARTY-NOTICES.md");
        Assert.Contains("VT323", notices, StringComparison.Ordinal);
        Assert.Contains("SIL Open Font License, Version 1.1", notices, StringComparison.Ordinal);
        Assert.Contains(".NET Foundation", notices, StringComparison.Ordinal);
        Assert.Contains("Inno Setup License", notices, StringComparison.Ordinal);
    }

    [Fact]
    public void Gitignore_excludes_build_output_local_data_and_secrets()
    {
        var gitignore = Read(".gitignore");

        foreach (var pattern in new[] { "[Bb]in/", "[Oo]bj/", "publish/", "dist/", "settings.json", "crash.log", "unknown-apps*.json", "*.pfx", "*.key" })
        {
            Assert.Contains(pattern, gitignore, StringComparison.Ordinal);
        }
    }

    [GeneratedRegex(@"\.(GetAsync|SendAsync|GetStreamAsync|GetStringAsync|GetByteArrayAsync|PostAsync|PutAsync|DeleteAsync)\(")]
    private static partial Regex HttpCallRegex();

    // GitHub tokens, private keys, AWS keys, Slack tokens and inline base64 PFX blobs.
    [GeneratedRegex(@"gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}|-----BEGIN [A-Z ]*PRIVATE KEY-----|AKIA[0-9A-Z]{16}|xox[baprs]-[A-Za-z0-9-]{10,}|MII[A-Za-z0-9+/]{200,}")]
    private static partial Regex SecretRegex();
}
