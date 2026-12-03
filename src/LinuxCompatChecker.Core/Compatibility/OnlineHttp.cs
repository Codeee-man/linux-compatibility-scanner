using System.Net;
using System.Net.Http.Headers;

namespace LinuxCompatChecker.Core.Compatibility;

/// <summary>
/// Privacy-preserving HTTP defaults for the public read-only compatibility sources: no cookies, no credentials,
/// no referrer, and only a generic product User-Agent plus an Accept header.
/// </summary>
internal static class OnlineHttp
{
    public const string UserAgentProduct = "LinuxCompatChecker";

    public static HttpMessageHandler CreateDefaultHandler() => new SocketsHttpHandler
    {
        UseCookies = false,
        Credentials = null,
        PreAuthenticate = false,
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 3,
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectTimeout = TimeSpan.FromSeconds(8),
    };

    public static HttpClient CreateClient(HttpMessageHandler? handler, long maxResponseBytes)
    {
        var client = new HttpClient(handler ?? CreateDefaultHandler(), disposeHandler: handler is null)
        {
            Timeout = Timeout.InfiniteTimeSpan, // per-request timeouts are applied with linked tokens
            MaxResponseContentBufferSize = maxResponseBytes,
        };

        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(UserAgentProduct, "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }
}
