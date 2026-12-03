using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Presentation.ViewModels;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Presentation;

public sealed class ScanResultRowViewModelTests
{
    private readonly RecordingUrlLauncher _launcher = new();

    [Fact]
    public void App_row_shows_tag_publisher_and_notes()
    {
        var row = new ScanResultRowViewModel(
            MainViewModelTests.Result("Google Chrome", CompatibilityStatus.Full, "Google LLC", notes: "Official native Linux builds."), _launcher);

        Assert.Equal("APP · Google LLC · Official native Linux builds.", row.Metadata);
        Assert.Equal("FULL", row.StatusLabel);
        Assert.False(row.IsGame);
        Assert.True(row.IsDimmed);
        Assert.False(row.IsUnknown);
    }

    [Fact]
    public void Game_row_shows_steam_id_instead_of_publisher()
    {
        var row = new ScanResultRowViewModel(
            MainViewModelTests.Result("ELDEN RING", CompatibilityStatus.Full, steamAppId: 1245620, notes: "ProtonDB: Gold"), _launcher);

        Assert.Equal("GAME · Steam ID 1245620 · ProtonDB: Gold", row.Metadata);
        Assert.True(row.IsGame);
    }

    [Fact]
    public void Gog_row_shows_gog_id()
    {
        var result = new LinuxCompatChecker.Core.Compatibility.CompatibilityResult
        {
            App = Fakes.Apps.Gog("1207658924", "Some GOG Game"),
            Status = CompatibilityStatus.Full,
            Notes = "Official native Linux build on GOG",
        };

        Assert.Equal("GAME · GOG ID 1207658924 · Official native Linux build on GOG", new ScanResultRowViewModel(result, _launcher).Metadata);
    }

    [Fact]
    public void Unknown_rows_are_actionable_and_selectable()
    {
        var notified = 0;
        var row = new ScanResultRowViewModel(MainViewModelTests.Result("Tool", CompatibilityStatus.Unknown), _launcher, _ => notified++);

        Assert.True(row.IsUnknown);
        Assert.False(row.IsDimmed);
        row.IsSelected = true;
        row.IsSelected = true;

        Assert.True(row.IsSelected);
        Assert.Equal(1, notified);
        Assert.Equal("UNKNOWN", row.StatusLabel);
    }

    [Theory]
    [InlineData(CompatibilityStatus.Full)]
    [InlineData(CompatibilityStatus.Partial)]
    [InlineData(CompatibilityStatus.Bad)]
    [InlineData(CompatibilityStatus.None)]
    public void Resolved_rows_cannot_be_selected(CompatibilityStatus status)
    {
        var notified = 0;
        var row = new ScanResultRowViewModel(MainViewModelTests.Result("App", status), _launcher, _ => notified++);

        row.IsSelected = true;

        Assert.False(row.IsSelected);
        Assert.Equal(0, notified);
    }

    [Fact]
    public void Safe_source_link_opens_through_launcher()
    {
        var row = new ScanResultRowViewModel(
            MainViewModelTests.Result("App", CompatibilityStatus.Full, sourceUrl: "https://www.protondb.com/app/570"), _launcher);

        Assert.True(row.HasSource);
        Assert.True(row.OpenSourceCommand.CanExecute(null));
        row.OpenSourceCommand.Execute(null);

        Assert.Equal(["https://www.protondb.com/app/570"], _launcher.Opened);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://example.org/insecure")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData(@"C:\Windows\System32\cmd.exe")]
    public void Unsafe_or_missing_source_link_is_hidden_and_inert(string? url)
    {
        var row = new ScanResultRowViewModel(MainViewModelTests.Result("App", CompatibilityStatus.Full, sourceUrl: url), _launcher);

        Assert.False(row.HasSource);
        Assert.Null(row.SourceUrl);
        Assert.False(row.OpenSourceCommand.CanExecute(null));
        row.OpenSourceCommand.Execute(null);
        Assert.Empty(_launcher.Opened);
    }
}
