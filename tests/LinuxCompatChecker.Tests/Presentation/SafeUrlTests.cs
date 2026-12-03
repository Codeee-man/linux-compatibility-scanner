using LinuxCompatChecker.Presentation.Services;

namespace LinuxCompatChecker.Tests.Presentation;

public sealed class SafeUrlTests
{
    [Theory]
    [InlineData("https://www.protondb.com/app/1245620")]
    [InlineData("https://areweanticheatyet.com/")]
    [InlineData("https://code.visualstudio.com/docs/setup/linux")]
    [InlineData("https://www.chiark.greenend.org.uk/~sgtatham/putty/")]
    [InlineData("https://zoom.us/download?os=linux&arch=x64")]
    [InlineData("HTTPS://EXAMPLE.ORG/Path")]
    public void Accepts_well_formed_https_urls(string url)
    {
        Assert.True(SafeUrl.TryCreate(url, out var uri));
        Assert.Equal(Uri.UriSchemeHttps, uri.Scheme);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("http://www.protondb.com/app/570")]
    [InlineData("ftp://example.org/file")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("file://server/share/payload.exe")]
    [InlineData("javascript:alert(document.cookie)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("vbscript:msgbox(1)")]
    [InlineData("ms-settings:privacy")]
    [InlineData("mailto:someone@example.org")]
    [InlineData(@"C:\Windows\System32\cmd.exe")]
    [InlineData(@"\\server\share\payload.exe")]
    [InlineData("/etc/passwd")]
    [InlineData("cmd.exe /c calc")]
    [InlineData("calc.exe")]
    [InlineData("https://example.org/a b")]
    [InlineData("https://example.org/\"&calc")]
    [InlineData("https://example.org/path|calc")]
    [InlineData("https://user:password@example.org/")]
    [InlineData("https://")]
    [InlineData("https:///path-only")]
    [InlineData("https://example.org/\nSet-Cookie: x")]
    [InlineData("www.protondb.com/app/570")]
    public void Rejects_everything_else(string? url)
    {
        Assert.False(SafeUrl.TryCreate(url, out _), url);
        Assert.False(SafeUrl.IsSafe(url));
    }

    [Fact]
    public void Rejects_overlong_urls()
    {
        Assert.False(SafeUrl.IsSafe("https://example.org/" + new string('a', SafeUrl.MaxLength)));
    }
}
