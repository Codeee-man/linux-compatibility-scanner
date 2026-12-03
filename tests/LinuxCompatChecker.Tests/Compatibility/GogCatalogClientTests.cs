using System.Net;
using LinuxCompatChecker.Core.Compatibility;
using LinuxCompatChecker.Tests.Fakes;

namespace LinuxCompatChecker.Tests.Compatibility;

public sealed class GogCatalogClientTests
{
    internal static string Product(bool linux, string slug = "unreal_tournament_2004_ece") =>
        "{\"id\":1207658924,\"title\":\"Unreal Tournament 2004 Editor's Choice Edition\",\"slug\":\"" + slug + "\"," +
        "\"content_system_compatibility\":{\"windows\":true,\"osx\":false,\"linux\":" + (linux ? "true" : "false") + "}," +
        "\"links\":{\"product_card\":\"https://www.gog.com/en/game/" + slug + "\"}}";

    [Fact]
    public async Task Native_linux_build_is_reported_with_store_url()
    {
        using var client = new GogCatalogClient(FakeHttpHandler.Json(Product(linux: true)));
        var lookup = await client.GetProductAsync("1207658924", CancellationToken.None);

        Assert.Equal(LookupOutcome.Found, lookup.Outcome);
        Assert.True(lookup.HasNativeLinuxBuild);
        Assert.Equal("https://www.gog.com/en/game/unreal_tournament_2004_ece", lookup.StoreUrl);
    }

    [Fact]
    public async Task Windows_only_release_is_found_without_linux()
    {
        using var client = new GogCatalogClient(FakeHttpHandler.Json(Product(linux: false)));
        var lookup = await client.GetProductAsync("1", CancellationToken.None);

        Assert.Equal(LookupOutcome.Found, lookup.Outcome);
        Assert.False(lookup.HasNativeLinuxBuild);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("../../evil")]
    [InlineData("Has Spaces")]
    [InlineData("")]
    public void Unsafe_slugs_fall_back_to_the_store_home(string slug)
    {
        Assert.Equal(CompatibilitySources.GogStoreUrl, GogCatalogClient.BuildStoreUrl(slug));
    }

    [Fact]
    public async Task Missing_slug_and_missing_compatibility_block_are_handled()
    {
        using var client = new GogCatalogClient(FakeHttpHandler.Json("""{"id":5,"title":"X"}"""));
        var lookup = await client.GetProductAsync("5", CancellationToken.None);

        Assert.Equal(LookupOutcome.Found, lookup.Outcome);
        Assert.False(lookup.HasNativeLinuxBuild);
        Assert.Equal(CompatibilitySources.GogStoreUrl, lookup.StoreUrl);
    }

    [Fact]
    public async Task Http_404_is_not_found_and_errors_are_unavailable()
    {
        using var missing = new GogCatalogClient(FakeHttpHandler.Status(HttpStatusCode.NotFound));
        Assert.Equal(LookupOutcome.NotFound, (await missing.GetProductAsync("1", CancellationToken.None)).Outcome);

        using var limited = new GogCatalogClient(FakeHttpHandler.Status(HttpStatusCode.TooManyRequests));
        Assert.Equal("HTTP 429", (await limited.GetProductAsync("1", CancellationToken.None)).FailureReason);

        using var offline = new GogCatalogClient(FakeHttpHandler.Throws(new HttpRequestException("offline")));
        Assert.Equal(LookupOutcome.Unavailable, (await offline.GetProductAsync("1", CancellationToken.None)).Outcome);

        using var garbage = new GogCatalogClient(FakeHttpHandler.Json("<html/>"));
        Assert.Equal(LookupOutcome.Unavailable, (await garbage.GetProductAsync("1", CancellationToken.None)).Outcome);

        using var hung = new GogCatalogClient(FakeHttpHandler.Hangs(), timeout: TimeSpan.FromMilliseconds(80));
        Assert.Equal("timeout", (await hung.GetProductAsync("1", CancellationToken.None)).FailureReason);
    }

    [Fact]
    public async Task Request_contains_only_the_public_numeric_id()
    {
        var handler = FakeHttpHandler.Json(Product(linux: true));
        using var client = new GogCatalogClient(handler);
        await client.GetProductAsync("1207658924", CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.gog.com/products/1207658924", request.RequestUri!.AbsoluteUri);
        Assert.Null(request.Content);
        Assert.Equal(["Accept", "User-Agent"], request.Headers.Select(h => h.Key).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("Cyberpunk 2077")]
    [InlineData("12 34")]
    [InlineData("1?q=name")]
    public async Task Rejects_non_numeric_ids(string id)
    {
        using var client = new GogCatalogClient(FakeHttpHandler.Json(Product(true)));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetProductAsync(id, CancellationToken.None));
    }

    [Fact]
    public async Task Concurrency_is_bounded()
    {
        var handler = new FakeHttpHandler(async (_, ct) =>
        {
            await Task.Delay(30, ct);
            return FakeHttpHandler.JsonResponse(Product(true));
        });
        using var client = new GogCatalogClient(handler, maxConcurrency: 5);

        await Task.WhenAll(Enumerable.Range(1, 20).Select(i => client.GetProductAsync(i.ToString(System.Globalization.CultureInfo.InvariantCulture), CancellationToken.None)));

        Assert.InRange(handler.MaxConcurrentRequests, 1, 5);
    }
}
