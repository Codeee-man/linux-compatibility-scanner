using System.Text.Json;

namespace LinuxCompatChecker.Core.Compatibility;

/// <summary>Downloads the AreWeAntiCheatYet dataset.</summary>
public interface IAntiCheatClient
{
    /// <summary>
    /// Downloads and parses the dataset. Returns <see cref="AntiCheatDataset.Unavailable"/> instead of throwing
    /// when offline; only caller cancellation is propagated.
    /// </summary>
    Task<AntiCheatDataset> LoadDatasetAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Read-only client for the public AreWeAntiCheatYet <c>games.json</c> dataset. The download is a plain GET of a
/// static file: nothing about the user or their installed games is sent. The orchestrator calls it once per scan
/// session and keeps the result in memory for that scan.
/// </summary>
public sealed class AntiCheatClient : IAntiCheatClient, IDisposable
{
    /// <summary>Public dataset URL.</summary>
    public static readonly Uri DatasetUri = new("https://raw.githubusercontent.com/AreWeAntiCheatYet/AreWeAntiCheatYet/master/games.json");

    /// <summary>Default download timeout.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);

    private const long MaxResponseBytes = 32L * 1024 * 1024;

    private readonly HttpClient _http;
    private readonly TimeSpan _timeout;

    /// <summary>Creates a client.</summary>
    /// <param name="handler">Optional message handler (tests inject a fake; the caller keeps ownership).</param>
    /// <param name="timeout">Download timeout (default 20 s).</param>
    public AntiCheatClient(HttpMessageHandler? handler = null, TimeSpan? timeout = null)
    {
        _http = OnlineHttp.CreateClient(handler, MaxResponseBytes);
        _timeout = timeout ?? DefaultTimeout;
    }

    /// <inheritdoc />
    public async Task<AntiCheatDataset> LoadDatasetAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_timeout);

            using var response = await _http.GetAsync(DatasetUri, HttpCompletionOption.ResponseContentRead, timeoutCts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return AntiCheatDataset.Unavailable($"HTTP {(int)response.StatusCode}");
            }

            var json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            return AntiCheatDataset.Parse(json);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return AntiCheatDataset.Unavailable("timeout");
        }
        catch (HttpRequestException)
        {
            return AntiCheatDataset.Unavailable("network error");
        }
        catch (JsonException)
        {
            return AntiCheatDataset.Unavailable("invalid response");
        }
    }

    /// <inheritdoc />
    public void Dispose() => _http.Dispose();
}
