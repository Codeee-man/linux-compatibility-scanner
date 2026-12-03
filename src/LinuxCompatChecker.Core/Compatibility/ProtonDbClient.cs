using System.Globalization;
using System.Net;
using System.Text.Json;
using LinuxCompatChecker.Core.Models;

namespace LinuxCompatChecker.Core.Compatibility;

/// <summary>Outcome of an online lookup.</summary>
public enum LookupOutcome
{
    /// <summary>The source returned data.</summary>
    Found = 0,

    /// <summary>The source has no data for this item (e.g. HTTP 404).</summary>
    NotFound = 1,

    /// <summary>Offline, timed out, rate-limited, server error or unparseable response.</summary>
    Unavailable = 2,
}

/// <summary>Result of a ProtonDB summary lookup.</summary>
/// <param name="AppId">Steam AppID queried.</param>
/// <param name="Outcome">Lookup outcome.</param>
/// <param name="Tier">Raw ProtonDB tier (e.g. <c>gold</c>), when found.</param>
/// <param name="Status">Mapped compatibility status.</param>
/// <param name="FailureReason">Short reason when <see cref="LookupOutcome.Unavailable"/>.</param>
public sealed record ProtonDbSummary(int AppId, LookupOutcome Outcome, string? Tier, CompatibilityStatus Status, string? FailureReason = null)
{
    /// <summary>Display tier, e.g. <c>Gold</c>, or <see langword="null"/>.</summary>
    public string? TierDisplay => string.IsNullOrWhiteSpace(Tier) ? null : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Tier.Trim().ToLowerInvariant());
}

/// <summary>Looks up ProtonDB compatibility summaries by Steam AppID.</summary>
public interface IProtonDbClient
{
    /// <summary>Fetches the summary for <paramref name="appId"/>. Never throws for network failures.</summary>
    Task<ProtonDbSummary> GetSummaryAsync(int appId, CancellationToken cancellationToken);
}

/// <summary>
/// Read-only ProtonDB client for <c>https://www.protondb.com/api/v1/reports/summaries/{appId}.json</c>.
/// Privacy: the request URL contains only the public numeric AppID; no cookies, credentials, query parameters
/// or bodies are sent. Concurrency is bounded and each request has a short timeout.
/// </summary>
public sealed class ProtonDbClient : IProtonDbClient, IDisposable
{
    /// <summary>Maximum concurrent requests by default.</summary>
    public const int DefaultMaxConcurrency = 5;

    /// <summary>Default per-request timeout.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(8);

    private const long MaxResponseBytes = 256 * 1024;

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _gate;
    private readonly TimeSpan _timeout;

    /// <summary>Creates a client.</summary>
    /// <param name="handler">Optional message handler (tests inject a fake; the caller keeps ownership).</param>
    /// <param name="maxConcurrency">Maximum simultaneous requests.</param>
    /// <param name="timeout">Per-request timeout (default 8 s).</param>
    public ProtonDbClient(HttpMessageHandler? handler = null, int maxConcurrency = DefaultMaxConcurrency, TimeSpan? timeout = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxConcurrency, 1);
        _http = OnlineHttp.CreateClient(handler, MaxResponseBytes);
        _gate = new SemaphoreSlim(maxConcurrency, maxConcurrency);
        _timeout = timeout ?? DefaultTimeout;
    }

    /// <summary>Public summary endpoint for an AppID.</summary>
    public static Uri BuildSummaryUri(int appId) =>
        new($"https://www.protondb.com/api/v1/reports/summaries/{appId.ToString(CultureInfo.InvariantCulture)}.json");

    /// <summary>
    /// Maps a ProtonDB tier: <c>native</c>/<c>platinum</c>/<c>gold</c> → Full, <c>silver</c> → Partial,
    /// <c>bronze</c> → Bad, <c>borked</c> → None, anything else (<c>pending</c>, missing) → Unknown.
    /// </summary>
    public static CompatibilityStatus MapTier(string? tier) => tier?.Trim().ToLowerInvariant() switch
    {
        "native" or "platinum" or "gold" => CompatibilityStatus.Full,
        "silver" => CompatibilityStatus.Partial,
        "bronze" => CompatibilityStatus.Bad,
        "borked" => CompatibilityStatus.None,
        _ => CompatibilityStatus.Unknown,
    };

    /// <inheritdoc />
    public async Task<ProtonDbSummary> GetSummaryAsync(int appId, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(appId);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_timeout);

            using var request = new HttpRequestMessage(HttpMethod.Get, BuildSummaryUri(appId));
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutCts.Token).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new ProtonDbSummary(appId, LookupOutcome.NotFound, null, CompatibilityStatus.Unknown);
            }

            if (!response.IsSuccessStatusCode)
            {
                return Unavailable(appId, $"HTTP {(int)response.StatusCode}");
            }

            var json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            var tier = ReadTier(json);
            return new ProtonDbSummary(appId, LookupOutcome.Found, tier, MapTier(tier));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Unavailable(appId, "timeout");
        }
        catch (HttpRequestException)
        {
            return Unavailable(appId, "network error");
        }
        catch (JsonException)
        {
            return Unavailable(appId, "invalid response");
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

    private static string? ReadTier(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("tier", out var tier)
            && tier.ValueKind == JsonValueKind.String
                ? tier.GetString()
                : null;
    }

    private static ProtonDbSummary Unavailable(int appId, string reason) =>
        new(appId, LookupOutcome.Unavailable, null, CompatibilityStatus.Unknown, reason);
}
