using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using LinuxCompatChecker.Core.Scanning.Gog;

namespace LinuxCompatChecker.Core.Compatibility;

/// <summary>Result of a GOG catalog product lookup.</summary>
/// <param name="GameId">GOG game ID queried.</param>
/// <param name="Outcome">Lookup outcome.</param>
/// <param name="HasNativeLinuxBuild"><c>content_system_compatibility.linux</c>, when found.</param>
/// <param name="StoreUrl">Validated https store page, when found.</param>
/// <param name="FailureReason">Short reason when <see cref="LookupOutcome.Unavailable"/>.</param>
public sealed record GogProductLookup(string GameId, LookupOutcome Outcome, bool HasNativeLinuxBuild, string? StoreUrl, string? FailureReason = null);

/// <summary>Looks up GOG products by public numeric game ID.</summary>
public interface IGogCatalogClient
{
    /// <summary>Fetches product data for <paramref name="gameId"/>. Never throws for network failures.</summary>
    Task<GogProductLookup> GetProductAsync(string gameId, CancellationToken cancellationToken);
}

/// <summary>
/// Read-only client for GOG's official public product API <c>https://api.gog.com/products/{gameId}</c>.
/// Privacy: the request URL contains only the public numeric game ID; no cookies, credentials, query parameters or
/// bodies are sent. Concurrency is bounded and each request has a short timeout.
/// </summary>
public sealed partial class GogCatalogClient : IGogCatalogClient, IDisposable
{
    /// <summary>Maximum concurrent requests by default.</summary>
    public const int DefaultMaxConcurrency = 5;

    /// <summary>Default per-request timeout.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(8);

    private const long MaxResponseBytes = 2 * 1024 * 1024;

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _gate;
    private readonly TimeSpan _timeout;

    /// <summary>Creates a client.</summary>
    /// <param name="handler">Optional message handler (tests inject a fake; the caller keeps ownership).</param>
    /// <param name="maxConcurrency">Maximum simultaneous requests.</param>
    /// <param name="timeout">Per-request timeout (default 8 s).</param>
    public GogCatalogClient(HttpMessageHandler? handler = null, int maxConcurrency = DefaultMaxConcurrency, TimeSpan? timeout = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxConcurrency, 1);
        _http = OnlineHttp.CreateClient(handler, MaxResponseBytes);
        _gate = new SemaphoreSlim(maxConcurrency, maxConcurrency);
        _timeout = timeout ?? DefaultTimeout;
    }

    /// <summary>Public product endpoint for a game ID.</summary>
    public static Uri BuildProductUri(string gameId)
    {
        if (!GogLibraryScanner.IsValidGameId(gameId))
        {
            throw new ArgumentException("GOG game IDs are numeric.", nameof(gameId));
        }

        return new Uri($"https://api.gog.com/products/{gameId}");
    }

    /// <summary>Store page for a product slug, or the GOG home page when the slug is missing or unsafe.</summary>
    public static string BuildStoreUrl(string? slug) =>
        slug is not null && SlugRegex().IsMatch(slug) ? $"https://www.gog.com/en/game/{slug}" : CompatibilitySources.GogStoreUrl;

    /// <inheritdoc />
    public async Task<GogProductLookup> GetProductAsync(string gameId, CancellationToken cancellationToken)
    {
        var uri = BuildProductUri(gameId);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_timeout);

            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutCts.Token).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new GogProductLookup(gameId, LookupOutcome.NotFound, false, null);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new GogProductLookup(gameId, LookupOutcome.Unavailable, false, null, $"HTTP {(int)response.StatusCode}");
            }

            var json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            var (linux, slug) = Parse(json);
            return new GogProductLookup(gameId, LookupOutcome.Found, linux, BuildStoreUrl(slug));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new GogProductLookup(gameId, LookupOutcome.Unavailable, false, null, "timeout");
        }
        catch (HttpRequestException)
        {
            return new GogProductLookup(gameId, LookupOutcome.Unavailable, false, null, "network error");
        }
        catch (JsonException)
        {
            return new GogProductLookup(gameId, LookupOutcome.Unavailable, false, null, "invalid response");
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _http.Dispose();
        _gate.Dispose();
    }

    private static (bool Linux, string? Slug) Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("GOG product response must be an object.");
        }

        var linux = root.TryGetProperty("content_system_compatibility", out var systems)
            && systems.ValueKind == JsonValueKind.Object
            && systems.TryGetProperty("linux", out var linuxFlag)
            && linuxFlag.ValueKind == JsonValueKind.True;

        var slug = root.TryGetProperty("slug", out var slugElement) && slugElement.ValueKind == JsonValueKind.String
            ? slugElement.GetString()
            : null;

        return (linux, slug);
    }

    [GeneratedRegex("^[a-z0-9_]{1,120}$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugRegex();
}
