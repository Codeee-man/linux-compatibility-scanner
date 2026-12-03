using System.Net;
using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Compatibility;

public sealed class AntiCheatClientTests
{
    internal const string GamesJson = """
        [
          {
            "url": "https://example.org/pubg", "name": "PUBG: BATTLEGROUNDS", "logo": "", "native": false,
            "status": "Denied", "reference": "", "anticheats": ["BattlEye"], "notes": [],
            "storeIds": { "steam": "578080" }, "slug": "pubg-battlegrounds"
          },
          {
            "name": "Apex Legends", "status": "Broken", "anticheats": ["Easy Anti-Cheat"],
            "storeIds": { "steam": 1172470 }, "slug": "apex-legends"
          },
          {
            "name": "ELDEN RING", "status": "Supported", "anticheats": ["Easy Anti-Cheat"],
            "storeIds": { "steam": "1245620" }, "slug": "elden-ring"
          },
          {
            "name": "Some Running Game", "status": "Running", "anticheats": ["Equ8"], "storeIds": {}
          },
          {
            "name": "VALORANT", "status": "denied", "anticheats": ["Vanguard"], "storeIds": { "epic": { "namespace": "x" } }
          },
          { "status": "Supported" },
          "not an object"
        ]
        """;

    [Fact]
    public void Parses_games_skipping_malformed_items()
    {
        var dataset = AntiCheatDataset.Parse(GamesJson);

        Assert.True(dataset.IsAvailable);
        Assert.Equal(5, dataset.Games.Count);
        var pubg = dataset.Games[0];
        Assert.Equal(AntiCheatStatus.Denied, pubg.Status);
        Assert.Equal(["BattlEye"], pubg.AntiCheats);
        Assert.Equal(578080, pubg.SteamAppId);
        Assert.True(pubg.IsBlocking);
    }

    [Fact]
    public void Steam_ids_may_be_strings_or_numbers()
    {
        var dataset = AntiCheatDataset.Parse(GamesJson);

        Assert.Equal("Apex Legends", dataset.Find(1172470, null)?.Name);
        Assert.Equal("ELDEN RING", dataset.Find(1245620, null)?.Name);
    }

    [Fact]
    public void Finds_by_app_id_first_then_exact_normalized_title()
    {
        var dataset = AntiCheatDataset.Parse(GamesJson);

        Assert.Equal("ELDEN RING", dataset.Find(1245620, "Totally Different Name")?.Name);
        Assert.Equal("VALORANT", dataset.Find(null, "Valorant")?.Name);
        Assert.Equal("Some Running Game", dataset.Find(999, "Some Running Game")?.Name);
        Assert.Null(dataset.Find(999, "Some Running"));
        Assert.Null(dataset.Find(null, null));
    }

    [Theory]
    [InlineData("Supported", AntiCheatStatus.Supported)]
    [InlineData("running", AntiCheatStatus.Running)]
    [InlineData("Planned", AntiCheatStatus.Planned)]
    [InlineData("BROKEN", AntiCheatStatus.Broken)]
    [InlineData("Denied", AntiCheatStatus.Denied)]
    [InlineData("whatever", AntiCheatStatus.Unknown)]
    [InlineData(null, AntiCheatStatus.Unknown)]
    public void Parses_statuses(string? raw, AntiCheatStatus expected)
    {
        Assert.Equal(expected, AntiCheatDataset.ParseStatus(raw));
    }

    [Fact]
    public async Task Downloads_dataset_with_a_plain_get()
    {
        var handler = FakeHttpHandler.Json(GamesJson);
        using var client = new AntiCheatClient(handler);

        var dataset = await client.LoadDatasetAsync(CancellationToken.None);

        Assert.True(dataset.IsAvailable);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(AntiCheatClient.DatasetUri, request.RequestUri);
        Assert.Null(request.Content);
    }

    [Fact]
    public async Task Offline_errors_and_timeouts_return_unavailable_dataset()
    {
        using var offline = new AntiCheatClient(FakeHttpHandler.Throws(new HttpRequestException("offline")));
        Assert.False((await offline.LoadDatasetAsync(CancellationToken.None)).IsAvailable);

        using var rateLimited = new AntiCheatClient(FakeHttpHandler.Status(HttpStatusCode.TooManyRequests));
        var limited = await rateLimited.LoadDatasetAsync(CancellationToken.None);
        Assert.False(limited.IsAvailable);
        Assert.Equal("HTTP 429", limited.UnavailableReason);

        using var invalid = new AntiCheatClient(FakeHttpHandler.Json("""{"not":"an array"}"""));
        Assert.False((await invalid.LoadDatasetAsync(CancellationToken.None)).IsAvailable);

        using var hung = new AntiCheatClient(FakeHttpHandler.Hangs(), TimeSpan.FromMilliseconds(100));
        Assert.Equal("timeout", (await hung.LoadDatasetAsync(CancellationToken.None)).UnavailableReason);
    }
}
