using System.Net;
using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Compatibility;

public sealed class ProtonDbClientTests
{
    private static string Summary(string tier) =>
        $$"""{"bestReportedTier":"{{tier}}","confidence":"strong","score":0.8,"tier":"{{tier}}","total":120,"trendingTier":"{{tier}}"}""";

    [Theory]
    [InlineData("native", CompatibilityStatus.Full)]
    [InlineData("platinum", CompatibilityStatus.Full)]
    [InlineData("gold", CompatibilityStatus.Full)]
    [InlineData("GOLD", CompatibilityStatus.Full)]
    [InlineData("silver", CompatibilityStatus.Partial)]
    [InlineData("bronze", CompatibilityStatus.Bad)]
    [InlineData("borked", CompatibilityStatus.None)]
    [InlineData("pending", CompatibilityStatus.Unknown)]
    [InlineData("", CompatibilityStatus.Unknown)]
    [InlineData(null, CompatibilityStatus.Unknown)]
    public void Maps_tiers(string? tier, CompatibilityStatus expected)
    {
        Assert.Equal(expected, ProtonDbClient.MapTier(tier));
    }

    [Theory]
    [InlineData("gold", CompatibilityStatus.Full, "Gold")]
    [InlineData("native", CompatibilityStatus.Full, "Native")]
    [InlineData("silver", CompatibilityStatus.Partial, "Silver")]
    [InlineData("bronze", CompatibilityStatus.Bad, "Bronze")]
    [InlineData("borked", CompatibilityStatus.None, "Borked")]
    [InlineData("pending", CompatibilityStatus.Unknown, "Pending")]
    public async Task Fetches_and_maps_summary(string tier, CompatibilityStatus expected, string display)
    {
        using var client = new ProtonDbClient(FakeHttpHandler.Json(Summary(tier)));
        var summary = await client.GetSummaryAsync(1245620, CancellationToken.None);

        Assert.Equal(LookupOutcome.Found, summary.Outcome);
        Assert.Equal(expected, summary.Status);
        Assert.Equal(display, summary.TierDisplay);
    }

    [Fact]
    public async Task Missing_tier_is_unknown()
    {
        using var client = new ProtonDbClient(FakeHttpHandler.Json("""{"total":0}"""));
        var summary = await client.GetSummaryAsync(1, CancellationToken.None);

        Assert.Equal(LookupOutcome.Found, summary.Outcome);
        Assert.Equal(CompatibilityStatus.Unknown, summary.Status);
    }

    [Fact]
    public async Task Http_404_is_not_found_and_unknown()
    {
        using var client = new ProtonDbClient(FakeHttpHandler.Status(HttpStatusCode.NotFound));
        var summary = await client.GetSummaryAsync(1, CancellationToken.None);

        Assert.Equal(LookupOutcome.NotFound, summary.Outcome);
        Assert.Equal(CompatibilityStatus.Unknown, summary.Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Server_errors_and_rate_limits_are_unavailable(HttpStatusCode status)
    {
        using var client = new ProtonDbClient(FakeHttpHandler.Status(status));
        var summary = await client.GetSummaryAsync(1, CancellationToken.None);

        Assert.Equal(LookupOutcome.Unavailable, summary.Outcome);
        Assert.Equal(CompatibilityStatus.Unknown, summary.Status);
        Assert.Equal($"HTTP {(int)status}", summary.FailureReason);
    }

    [Fact]
    public async Task Network_failure_and_invalid_json_are_unavailable_not_exceptions()
    {
        using var offline = new ProtonDbClient(FakeHttpHandler.Throws(new HttpRequestException("No such host is known.")));
        Assert.Equal(LookupOutcome.Unavailable, (await offline.GetSummaryAsync(1, CancellationToken.None)).Outcome);

        using var garbage = new ProtonDbClient(FakeHttpHandler.Json("<html>blocked</html>"));
        Assert.Equal(LookupOutcome.Unavailable, (await garbage.GetSummaryAsync(1, CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task Timeout_is_unavailable()
    {
        using var client = new ProtonDbClient(FakeHttpHandler.Hangs(), timeout: TimeSpan.FromMilliseconds(100));
        var summary = await client.GetSummaryAsync(1, CancellationToken.None);

        Assert.Equal(LookupOutcome.Unavailable, summary.Outcome);
        Assert.Equal("timeout", summary.FailureReason);
    }

    [Fact]
    public async Task Caller_cancellation_propagates()
    {
        using var client = new ProtonDbClient(FakeHttpHandler.Hangs());
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetSummaryAsync(1, cts.Token));
    }

    [Fact]
    public async Task Request_contains_only_the_public_app_id()
    {
        var handler = FakeHttpHandler.Json(Summary("gold"));
        using var client = new ProtonDbClient(handler);
        await client.GetSummaryAsync(1245620, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://www.protondb.com/api/v1/reports/summaries/1245620.json", request.RequestUri!.AbsoluteUri);
        Assert.Null(request.Content);
        Assert.Equal(["Accept", "User-Agent"], request.Headers.Select(h => h.Key).Order(StringComparer.Ordinal));
        Assert.Equal("LinuxCompatChecker/1.0", request.Headers.UserAgent.ToString());
        Assert.DoesNotContain(Environment.UserName, request.Headers.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.MachineName, request.Headers.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Concurrency_is_bounded()
    {
        var handler = new FakeHttpHandler(async (_, ct) =>
        {
            await Task.Delay(30, ct);
            return FakeHttpHandler.JsonResponse(Summary("gold"));
        });
        using var client = new ProtonDbClient(handler, maxConcurrency: 5);

        await Task.WhenAll(Enumerable.Range(1, 25).Select(id => client.GetSummaryAsync(id, CancellationToken.None)));

        Assert.Equal(25, handler.Requests.Count);
        Assert.InRange(handler.MaxConcurrentRequests, 1, 5);
    }

    [Fact]
    public async Task Rejects_invalid_app_ids()
    {
        using var client = new ProtonDbClient(FakeHttpHandler.Json(Summary("gold")));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetSummaryAsync(0, CancellationToken.None));
    }

    [Fact]
    public void App_url_points_to_public_protondb_page()
    {
        Assert.Equal("https://www.protondb.com/app/570", CompatibilitySources.ProtonDbAppUrl(570));
    }
}
