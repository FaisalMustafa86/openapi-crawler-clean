using System.Net.Http.Headers;
using System.Text.Json;
using OpenApiCrawler.Utilities;

namespace OpenApiCrawler.Services;

/// <summary>
/// Queries the GitHub Code Search API to discover OpenAPI spec URLs.
/// Returns raw-content URLs that can be fetched directly.
/// </summary>
public class GitHubDiscoveryService
{
    private readonly HttpClient _http;
    private readonly CrawlerLogger _log;
    private readonly int _maxResults;

    private static readonly string[] SearchFilenames =
    {
        "filename:openapi.yaml",
        "filename:openapi.json",
        "filename:swagger.yaml",
        "filename:swagger.json"
    };

    public GitHubDiscoveryService(HttpClient http, CrawlerLogger log, int maxResults = 50)
    {
        _http       = http;
        _log        = log;
        _maxResults = maxResults;
    }

    /// <summary>
    /// Searches GitHub and returns a list of raw-content URLs.
    /// Stops once <see cref="_maxResults"/> URLs have been collected.
    /// </summary>
    public async Task<List<string>> DiscoverAsync(CancellationToken ct = default)
    {
        var discovered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var query in SearchFilenames)
        {
            if (discovered.Count >= _maxResults) break;

            int perPage = Math.Min(30, _maxResults - discovered.Count);
            var url = $"https://api.github.com/search/code?q={Uri.EscapeDataString(query)}&per_page={perPage}";

            _log.Info("GitHub search", new { query, url });

            try
            {
                var response = await _http.GetAsync(url, ct);
                if (!response.IsSuccessStatusCode)
                {
                    _log.Warn("GitHub search failed", new { status = (int)response.StatusCode, query });
                    continue;
                }

                var json    = await response.Content.ReadAsStringAsync(ct);
                var rawUrls = ExtractRawUrls(json);

                foreach (var rawUrl in rawUrls)
                {
                    if (discovered.Count >= _maxResults) break;
                    discovered.Add(rawUrl);
                }

                _log.Info("GitHub search results", new { query, found = rawUrls.Count, total = discovered.Count });

                // Respect GitHub's rate limit (1 req/s is safe for search API)
                await Task.Delay(1500, ct);
            }
            catch (Exception ex)
            {
                _log.Error("GitHub search exception", new { query, error = ex.Message });
            }
        }

        return discovered.ToList();
    }

    // ── Private helpers ───────────────────────────────────────────────────

    private static List<string> ExtractRawUrls(string json)
    {
        var urls = new List<string>();
        try
        {
            using var doc  = JsonDocument.Parse(json);
            var items = doc.RootElement.GetProperty("items");
            foreach (var item in items.EnumerateArray())
            {
                // html_url looks like: https://github.com/owner/repo/blob/branch/path/openapi.yaml
                // raw url:             https://raw.githubusercontent.com/owner/repo/branch/path/openapi.yaml
                if (!item.TryGetProperty("html_url", out var htmlProp)) continue;
                var htmlUrl = htmlProp.GetString() ?? "";

                var rawUrl = htmlUrl
                    .Replace("https://github.com/", "https://raw.githubusercontent.com/")
                    .Replace("/blob/", "/");

                if (!string.IsNullOrEmpty(rawUrl))
                    urls.Add(rawUrl);
            }
        }
        catch { /* malformed response */ }
        return urls;
    }
}
