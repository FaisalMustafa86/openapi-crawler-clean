using OpenApiCrawler.Utilities;

namespace OpenApiCrawler.Services;

/// <summary>
/// Fetches raw spec content over HTTP with:
///   - ETag / Last-Modified conditional requests (skip unchanged content)
///   - Exponential backoff retry
/// </summary>
public class SpecFetcher
{
    private readonly HttpClient _http;
    private readonly CrawlerLogger _log;
    private readonly int _maxRetries;
    private readonly int _baseDelayMs;

    public record FetchResult(
        bool Success,
        string? Content,
        string? ETag,
        string? LastModified,
        bool NotModified,
        string? ErrorMessage);

    public SpecFetcher(HttpClient http, CrawlerLogger log, int maxRetries = 3, int baseDelayMs = 500)
    {
        _http        = http;
        _log         = log;
        _maxRetries  = maxRetries;
        _baseDelayMs = baseDelayMs;
    }

    /// <summary>
    /// Fetch <paramref name="url"/>, optionally supplying a cached ETag or Last-Modified
    /// to get a 304 Not Modified if the spec hasn't changed.
    /// </summary>
    public async Task<FetchResult> FetchAsync(
        string url,
        string? cachedETag          = null,
        string? cachedLastModified  = null,
        CancellationToken ct        = default)
    {
        Exception? lastEx = null;

        for (int attempt = 1; attempt <= _maxRetries; attempt++)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);

                if (cachedETag is not null)
                    req.Headers.TryAddWithoutValidation("If-None-Match", cachedETag);
                else if (cachedLastModified is not null)
                    req.Headers.TryAddWithoutValidation("If-Modified-Since", cachedLastModified);

                using var resp = await _http.SendAsync(req, ct);

                if ((int)resp.StatusCode == 304)
                    return new FetchResult(true, null, cachedETag, cachedLastModified, true, null);

                if (!resp.IsSuccessStatusCode)
                {
                    _log.Warn("Fetch non-success", new { url, status = (int)resp.StatusCode, attempt });
                    lastEx = new HttpRequestException($"HTTP {(int)resp.StatusCode}");
                    await BackoffAsync(attempt, ct);
                    continue;
                }

                var content      = await resp.Content.ReadAsStringAsync(ct);
                var etag         = resp.Headers.ETag?.ToString();
                var lastModified = resp.Content.Headers.LastModified?.ToString("R");

                return new FetchResult(true, content, etag, lastModified, false, null);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.Warn("Fetch exception", new { url, attempt, error = ex.Message });
                lastEx = ex;
                await BackoffAsync(attempt, ct);
            }
        }

        return new FetchResult(false, null, null, null, false, lastEx?.Message ?? "Max retries exceeded");
    }

    private async Task BackoffAsync(int attempt, CancellationToken ct)
    {
        int delay = _baseDelayMs * (int)Math.Pow(2, attempt - 1);
        await Task.Delay(Math.Min(delay, 10_000), ct);
    }
}
