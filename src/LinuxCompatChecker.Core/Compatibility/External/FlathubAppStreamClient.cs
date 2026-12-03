using System.IO.Compression;
using System.Xml;

namespace LinuxCompatChecker.Core.Compatibility.External;

/// <summary>
/// Official primary source for desktop applications: Flathub's public AppStream catalog
/// (<c>https://dl.flathub.org/repo/appstream/x86_64/appstream.xml.gz</c>), downloaded once per scan and matched
/// locally — no installed application name is ever sent. The gzip stream is parsed incrementally (never loaded into
/// a DOM), with size caps against oversized or malicious payloads. Only verified publishers are indexed.
/// </summary>
public sealed class FlathubAppStreamClient : IExternalAppCompatibilitySource, IDisposable
{
    /// <summary>Public catalog URL.</summary>
    public static readonly Uri CatalogUri = new("https://dl.flathub.org/repo/appstream/x86_64/appstream.xml.gz");

    /// <summary>Default download + parse timeout for the bulk catalog.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Maximum compressed download size.</summary>
    public const long MaxCompressedBytes = 128L * 1024 * 1024;

    /// <summary>Maximum decompressed XML size.</summary>
    public const long MaxDecompressedBytes = 768L * 1024 * 1024;

    private readonly HttpClient _http;
    private readonly TimeSpan _timeout;

    /// <summary>Creates a client.</summary>
    /// <param name="handler">Optional message handler (tests inject a fake; the caller keeps ownership).</param>
    /// <param name="timeout">Download + parse timeout (default 30 s).</param>
    public FlathubAppStreamClient(HttpMessageHandler? handler = null, TimeSpan? timeout = null)
    {
        _http = OnlineHttp.CreateClient(handler, MaxCompressedBytes);
        _timeout = timeout ?? DefaultTimeout;
    }

    /// <inheritdoc />
    public string Name => CompatibilitySources.FlathubVerified;

    /// <inheritdoc />
    public async Task<IExternalAppCatalog> LoadCatalogAsync(CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_timeout);
        var token = timeoutCts.Token;

        try
        {
            using var response = await _http.GetAsync(CatalogUri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return FlathubCatalog.Unavailable($"HTTP {(int)response.StatusCode}");
            }

            var network = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);

            // Synchronous XML parsing runs off the caller's thread; cancelling disposes the response so blocked reads end.
            using var abort = token.Register(response.Dispose);
            var components = await Task.Run(
                () =>
                {
                    using var compressed = new LengthLimitedStream(network, MaxCompressedBytes);
                    using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
                    using var xml = new LengthLimitedStream(gzip, MaxDecompressedBytes);
                    return FlathubAppStreamParser.Parse(xml, token);
                },
                token).ConfigureAwait(false);

            return FlathubCatalog.FromComponents(components);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or IOException && timeoutCts.IsCancellationRequested)
        {
            return FlathubCatalog.Unavailable("timeout");
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException)
        {
            return FlathubCatalog.Unavailable("invalid response");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or ObjectDisposedException)
        {
            return FlathubCatalog.Unavailable("network error");
        }
    }

    /// <inheritdoc />
    public void Dispose() => _http.Dispose();
}
