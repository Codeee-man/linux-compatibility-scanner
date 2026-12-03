using System.IO.Compression;
using System.Net;
using System.Text;
using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Compatibility.External;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Compatibility;

public sealed class FlathubAppStreamTests
{
    internal const string AppStreamXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <components version="1.0" origin="flathub">
          <!-- AppStream 1.0 developer block, short single-word name, localized names first -->
          <component type="desktop-application">
            <id>org.gimp.GIMP</id>
            <name xml:lang="cs">GIMP CZ</name>
            <name>GIMP</name>
            <name xml:lang="de">GIMP DE</name>
            <summary>Create images and edit photographs</summary>
            <developer id="org.gimp"><name xml:lang="de">Das GIMP Team</name><name>The GIMP Team</name></developer>
            <custom>
              <value key="flathub::verification::verified">true</value>
              <value key="flathub::verification::website">https://www.gimp.org</value>
            </custom>
          </component>
          <!-- Legacy developer_name, .desktop suffix, multi-word name -->
          <component type="desktop">
            <id>com.obsproject.Studio.desktop</id>
            <name>OBS Studio</name>
            <developer_name>OBS Project</developer_name>
            <custom><value key="flathub::verification::verified">true</value></custom>
          </component>
          <!-- Verified via the legacy <metadata> container -->
          <component type="desktop-application">
            <id>org.blender.Blender</id>
            <name>Blender</name>
            <developer_name>Blender Foundation</developer_name>
            <metadata>
              <value key="flathub::verification::verified">true</value>
              <value key="flathub::verification::website">blender.org</value>
            </metadata>
          </component>
          <!-- Unverified community wrapper: must be ignored -->
          <component type="desktop-application">
            <id>com.notepadplusplus.NotepadPlusPlus</id>
            <name>Notepad++</name>
            <developer_name>Community packager</developer_name>
            <custom><value key="flathub::verification::verified">false</value></custom>
          </component>
          <!-- No verification data at all: must be ignored -->
          <component type="desktop-application">
            <id>com.github.IsmaelMartinez.teams_for_linux</id>
            <name>Microsoft Teams</name>
          </component>
          <!-- Verified but not a desktop application: must be ignored -->
          <component type="console-application">
            <id>com.github.cli</id>
            <name>GitHub CLI</name>
            <custom><value key="flathub::verification::verified">true</value></custom>
          </component>
          <!-- Two verified apps with the same normalized name: ambiguous -->
          <component type="desktop-application">
            <id>org.gnome.Notes</id>
            <name>Notes</name>
            <developer_name>GNOME</developer_name>
            <custom><value key="flathub::verification::verified">true</value></custom>
          </component>
          <component type="desktop-application">
            <id>com.example.Notes</id>
            <name>Notes</name>
            <developer_name>Example Corp</developer_name>
            <custom><value key="flathub::verification::verified">true</value></custom>
          </component>
          <!-- Generic single-word name -->
          <component type="desktop-application">
            <id>org.gnome.Calculator</id>
            <name>Calculator</name>
            <developer><name>GNOME</name></developer>
            <custom><value key="flathub::verification::verified">true</value></custom>
          </component>
          <!-- Multi-word verified app used for precedence tests -->
          <component type="desktop-application">
            <id>com.visualstudio.code</id>
            <name>Visual Studio Code</name>
            <developer><name>Microsoft</name></developer>
            <description><p>Code editing. <em>Redefined.</em></p></description>
            <screenshots><screenshot type="default"><caption>Editor</caption><image>https://example.org/x.png</image></screenshot></screenshots>
            <custom><value key="flathub::verification::verified">true</value></custom>
          </component>
        </components>
        """;

    internal static byte[] Gzip(string xml)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            var bytes = Encoding.UTF8.GetBytes(xml);
            gzip.Write(bytes, 0, bytes.Length);
        }

        return output.ToArray();
    }

    internal static FakeHttpHandler GzipHandler(string xml = AppStreamXml) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Gzip(xml)) }));

    private static IReadOnlyList<FlathubComponent> Parse(string xml = AppStreamXml) =>
        FlathubAppStreamParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(xml)));

    [Fact]
    public void Indexes_only_verified_desktop_applications()
    {
        var ids = Parse().Select(c => c.Id).Order(StringComparer.Ordinal);

        Assert.Equal(
            ["com.example.Notes", "com.obsproject.Studio", "com.visualstudio.code", "org.blender.Blender", "org.gimp.GIMP", "org.gnome.Calculator", "org.gnome.Notes"],
            ids);
    }

    [Fact]
    public void Reads_unlocalized_name_developer_and_website()
    {
        var components = Parse().ToDictionary(c => c.Id);

        Assert.Equal(new FlathubComponent("org.gimp.GIMP", "GIMP", "The GIMP Team", "https://www.gimp.org"), components["org.gimp.GIMP"]);
        Assert.Equal("OBS Project", components["com.obsproject.Studio"].Developer); // legacy <developer_name>
        Assert.Equal("blender.org", components["org.blender.Blender"].VerifiedWebsite); // legacy <metadata>
        Assert.Equal("Visual Studio Code", components["com.visualstudio.code"].Name);
        Assert.Equal("https://flathub.org/apps/com.obsproject.Studio", components["com.obsproject.Studio"].AppUrl);
    }

    [Theory]
    [InlineData("org.mozilla.firefox.desktop", "org.mozilla.firefox")]
    [InlineData("org.mozilla.firefox", "org.mozilla.firefox")]
    [InlineData("  com.obsproject.Studio  ", "com.obsproject.Studio")]
    [InlineData("../../etc/passwd", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("has space", null)]
    [InlineData("", null)]
    public void Ids_are_normalized_and_validated(string raw, string? expected)
    {
        Assert.Equal(expected, FlathubAppStreamParser.NormalizeId(raw));
    }

    [Fact]
    public async Task Does_not_resolve_external_entities()
    {
        const string xxe = """
            <?xml version="1.0"?>
            <!DOCTYPE components [<!ENTITY xxe SYSTEM "file:///etc/passwd">]>
            <components><component type="desktop-application"><id>a.b.C</id><name>Evil &xxe;</name>
            <custom><value key="flathub::verification::verified">true</value></custom></component></components>
            """;

        // The DTD is ignored, so the entity is undeclared: the document is rejected and the file is never read.
        Assert.Throws<System.Xml.XmlException>(() => FlathubAppStreamParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(xxe))));

        using var client = new FlathubAppStreamClient(GzipHandler(xxe));
        var catalog = await client.LoadCatalogAsync(CancellationToken.None);
        Assert.False(catalog.IsAvailable);
        Assert.Equal("invalid response", catalog.UnavailableReason);
    }

    // ------------------------------------------------------------ matching

    private static FlathubCatalog Catalog() => FlathubCatalog.FromComponents(Parse());

    [Theory]
    [InlineData("OBS Studio", null, "com.obsproject.Studio")]                 // multi-word: name match is enough
    [InlineData("OBS Studio 30.2.2", null, "com.obsproject.Studio")]
    [InlineData("Microsoft Visual Studio Code", "Microsoft Corporation", null)] // different normalized name
    [InlineData("Visual Studio Code", "Microsoft Corporation", "com.visualstudio.code")]
    [InlineData("GIMP 2.10.38", "The GIMP Team", "org.gimp.GIMP")]              // short name + developer token
    [InlineData("GIMP 2.10.38", null, null)]                                    // short name without publisher
    [InlineData("GIMP 2.10.38", "Some Random Vendor", null)]                    // short name, wrong publisher
    [InlineData("Blender", "Blender Foundation", "org.blender.Blender")]        // single word + developer token
    [InlineData("Blender", "blender.org project", "org.blender.Blender")]       // single word + website domain token
    [InlineData("Calculator", "Microsoft Corporation", null)]                   // generic name, other publisher
    [InlineData("Notes", "GNOME", null)]                                         // ambiguous normalized name
    [InlineData("Notepad++", "Don Ho", null)]                                    // unverified on Flathub
    [InlineData("Microsoft Teams", "Microsoft Corporation", null)]              // unverified wrapper
    public void Matches_safely(string displayName, string? publisher, string? expectedId)
    {
        Assert.Equal(expectedId, Catalog().FindMatch(displayName, publisher)?.Id);
    }

    [Fact]
    public void Resolution_is_full_with_verified_source()
    {
        var result = Catalog().TryResolve(Apps.Registry("OBS Studio", "OBS Project"));

        Assert.NotNull(result);
        Assert.Equal(CompatibilityStatus.Full, result.Status);
        Assert.Equal(CompatibilitySources.FlathubVerified, result.SourceName);
        Assert.Equal(CompatibilitySources.FlathubVerifiedNote, result.Notes);
        Assert.Equal("https://flathub.org/apps/com.obsproject.Studio", result.SourceUrl);
        Assert.True(LinuxCompatChecker.Presentation.Services.SafeUrl.IsSafe(result.SourceUrl));
    }

    // ------------------------------------------------------------ client

    [Fact]
    public async Task Downloads_and_streams_the_gzipped_catalog_once_with_a_plain_get()
    {
        var handler = GzipHandler();
        using var client = new FlathubAppStreamClient(handler);

        var catalog = await client.LoadCatalogAsync(CancellationToken.None);

        Assert.True(catalog.IsAvailable);
        Assert.Equal(7, catalog.EntryCount);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://dl.flathub.org/repo/appstream/x86_64/appstream.xml.gz", request.RequestUri!.AbsoluteUri);
        Assert.Null(request.Content);
        Assert.Equal(["Accept", "User-Agent"], request.Headers.Select(h => h.Key).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Failures_return_an_unavailable_catalog_instead_of_throwing()
    {
        using var offline = new FlathubAppStreamClient(FakeHttpHandler.Throws(new HttpRequestException("No such host is known.")));
        Assert.Equal("network error", (await offline.LoadCatalogAsync(CancellationToken.None)).UnavailableReason);

        using var notFound = new FlathubAppStreamClient(FakeHttpHandler.Status(HttpStatusCode.ServiceUnavailable));
        Assert.Equal("HTTP 503", (await notFound.LoadCatalogAsync(CancellationToken.None)).UnavailableReason);

        using var notGzip = new FlathubAppStreamClient(FakeHttpHandler.Json("<components/>"));
        Assert.Equal("invalid response", (await notGzip.LoadCatalogAsync(CancellationToken.None)).UnavailableReason);

        using var badXml = new FlathubAppStreamClient(GzipHandler("<components><component"));
        Assert.Equal("invalid response", (await badXml.LoadCatalogAsync(CancellationToken.None)).UnavailableReason);

        using var hung = new FlathubAppStreamClient(FakeHttpHandler.Hangs(), TimeSpan.FromMilliseconds(80));
        var timedOut = await hung.LoadCatalogAsync(CancellationToken.None);
        Assert.False(timedOut.IsAvailable);
        Assert.Equal("timeout", timedOut.UnavailableReason);
        Assert.Null(timedOut.TryResolve(Apps.Registry("OBS Studio")));
    }

    [Fact]
    public async Task Caller_cancellation_propagates()
    {
        using var client = new FlathubAppStreamClient(FakeHttpHandler.Hangs());
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.LoadCatalogAsync(cts.Token));
    }
}
