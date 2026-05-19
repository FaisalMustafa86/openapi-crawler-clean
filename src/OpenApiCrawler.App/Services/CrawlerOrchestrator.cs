using OpenApiCrawler.Models;
using OpenApiCrawler.Utilities;

namespace OpenApiCrawler.Services;

/// <summary>
/// Orchestrates a full crawl run:
///   1. Collect URLs (seeds + GitHub discovery)
///   2. Fetch each spec (with ETag caching)
///   3. Parse → version → upsert into catalog
///   4. Save catalog and emit run report
/// </summary>
public class CrawlerOrchestrator
{
    private readonly CrawlerConfig _config;
    private readonly CrawlerLogger _log;
    private readonly HttpClient _http;

    public CrawlerOrchestrator(CrawlerConfig config, CrawlerLogger log, HttpClient http)
    {
        _config = config;
        _log    = log;
        _http   = http;
    }

    public async Task<RunReport> RunAsync(CancellationToken ct = default)
    {
        var runId = Guid.NewGuid().ToString("N")[..8];
        var startedAt = DateTime.UtcNow;

        _log.Info("Crawl run starting", new { runId, maxSpecs = _config.MaxSpecs });

        // ── 1. Load existing catalog ──────────────────────────────────────
        var store = new CatalogStore(_config.CatalogPath, _log);
        store.Load();

        // ── 2. Collect URLs ───────────────────────────────────────────────
        var allUrls = new List<string>(_config.SeedUrls);

        if (!string.IsNullOrWhiteSpace(_config.GitHubToken))
        {
            var discovery = new GitHubDiscoveryService(
                _http, _log, _config.MaxSpecs - allUrls.Count);
            var discovered = await discovery.DiscoverAsync(ct);
            allUrls.AddRange(discovered);
            _log.Info("Discovery complete", new { seedCount = _config.SeedUrls.Count, discoveredCount = discovered.Count });
        }
        else
        {
            _log.Warn("No GitHub token provided — only seed URLs will be crawled");
        }

        // Deduplicate and cap
        allUrls = allUrls
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(_config.MaxSpecs)
            .ToList();

        _log.Info("URL list ready", new { total = allUrls.Count });

        // ── 3. Fetch + parse + version ────────────────────────────────────
        var fetcher = new SpecFetcher(_http, _log, _config.MaxRetries, _config.RetryBaseDelayMs);
        var report  = new RunReport
        {
            RunId     = runId,
            StartedAt = startedAt.ToString("o")
        };

        foreach (var url in allUrls)
        {
            if (ct.IsCancellationRequested) break;

            var id       = CatalogStore.BuildId(url);
            var existing = store.Get(id);

            // Supply cached headers for conditional GET
            var fetchResult = await fetcher.FetchAsync(
                url,
                cachedETag:         null,   // extend: store etag per entry if desired
                cachedLastModified: null,
                ct);

            if (!fetchResult.Success)
            {
                _log.Warn("Fetch failed", new { url, error = fetchResult.ErrorMessage });
                report.FailedCount++;
                report.FailedUrls.Add(url);

                // Mark stale if we already have it
                if (existing is not null) { existing.Status = "stale"; store.Upsert(existing); }
                continue;
            }

            if (fetchResult.NotModified)
            {
                _log.Info("Not modified (304)", new { url });
                report.UnchangedCount++;
                continue;
            }

            var content = fetchResult.Content!;
            var hash    = ContentHasher.Compute(content);

            // Quick unchanged check by hash (catches servers that don't send ETags)
            if (existing is not null &&
                string.Equals(existing.ContentHash, hash, StringComparison.OrdinalIgnoreCase))
            {
                _log.Info("Content unchanged", new { url });
                report.UnchangedCount++;
                continue;
            }

            var parsed = SpecParser.Parse(content, url);
            if (!parsed.IsValid)
            {
                _log.Warn("Invalid spec", new { url, reason = parsed.ErrorMessage });
                report.InvalidCount++;

                var inv = existing ?? new CatalogEntry { Id = id, SourceUrl = url };
                inv.Status    = "invalid";
                inv.FetchedAt = DateTime.UtcNow.ToString("o");
                store.Upsert(inv);
                continue;
            }

            bool isNew = existing is null;
            var entry  = existing ?? new CatalogEntry { Id = id, SourceUrl = url };

            var change = VersionManager.Apply(
                entry,
                hash,
                parsed.ApiVersion,
                parsed.OasVersion,
                parsed.PathsCount,
                parsed.Title,
                parsed.Description,
                parsed.Servers,
                parsed.Tags,
                isNew);

            store.Upsert(entry);

            switch (change)
            {
                case VersionManager.ChangeKind.New:
                    _log.Info("New spec ingested", new { id, title = entry.Title, paths = entry.PathsCount });
                    report.NewCount++;
                    break;
                case VersionManager.ChangeKind.Updated:
                    _log.Info("Spec updated", new { id, title = entry.Title, newVersion = entry.LatestVersion });
                    report.UpdatedCount++;
                    break;
                case VersionManager.ChangeKind.Unchanged:
                    report.UnchangedCount++;
                    break;
            }

            // Small courtesy delay between fetches
            await Task.Delay(200, ct);
        }

        // ── 4. Save catalog ───────────────────────────────────────────────
        store.Save();

        report.FinishedAt = DateTime.UtcNow.ToString("o");

        _log.Info("Crawl run complete", new
        {
            runId,
            report.NewCount,
            report.UpdatedCount,
            report.UnchangedCount,
            report.FailedCount,
            report.InvalidCount
        });

        return report;
    }
}
