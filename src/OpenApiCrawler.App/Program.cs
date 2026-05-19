using System.Text.Json;
using OpenApiCrawler.Models;
using OpenApiCrawler.Services;
using OpenApiCrawler.Utilities;

// ── Configuration ─────────────────────────────────────────────────────────────
var config = new CrawlerConfig
{
    GitHubToken  = GetArg(args, "--token")      ?? Environment.GetEnvironmentVariable("GITHUB_TOKEN") ?? "",
    MaxSpecs     = int.TryParse(GetArg(args, "--max-specs") ?? Environment.GetEnvironmentVariable("MAX_SPECS"), out var ms) ? ms : 50,
    CatalogPath  = GetArg(args, "--catalog")    ?? Environment.GetEnvironmentVariable("CATALOG_PATH") ?? "catalog.json",
    LogPath      = GetArg(args, "--log")        ?? Environment.GetEnvironmentVariable("LOG_PATH")     ?? "crawler.log",
};

if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine("""
    OpenAPI Spec Crawler

    Usage:
      dotnet run -- [options]

    Options:
      --token      <token>    GitHub personal access token (or set GITHUB_TOKEN env var)
      --max-specs  <n>        Max specs to ingest per run (default: 50)
      --catalog    <path>     Path to catalog JSON file (default: catalog.json)
      --log        <path>     Path to structured log file (default: crawler.log)
      --help                  Show this help

    Examples:
      dotnet run -- --token ghp_xxx --max-specs 20
      GITHUB_TOKEN=ghp_xxx dotnet run
    """);
    return 0;
}

var runId = Guid.NewGuid().ToString("N")[..8];
var log   = new CrawlerLogger(runId, config.LogPath);

log.Info("OpenAPI Spec Crawler starting", new
{
    version  = "1.0.0",
    config.MaxSpecs,
    config.CatalogPath,
    hasToken = !string.IsNullOrEmpty(config.GitHubToken)
});

using var http = new HttpClient();
http.DefaultRequestHeaders.UserAgent.ParseAdd("OpenApiCrawler/1.0");
http.Timeout = TimeSpan.FromSeconds(30);

if (!string.IsNullOrEmpty(config.GitHubToken))
    http.DefaultRequestHeaders.Authorization =
        new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", config.GitHubToken);

var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

var orchestrator = new CrawlerOrchestrator(config, log, http);

try
{
    var report = await orchestrator.RunAsync(cts.Token);
    PrintReport(report);
    return 0;
}
catch (OperationCanceledException)
{
    log.Warn("Crawl cancelled by user");
    return 1;
}
catch (Exception ex)
{
    log.Error("Unexpected fatal error", new { error = ex.Message, stack = ex.StackTrace });
    return 2;
}

static string? GetArg(string[] args, string name)
{
    for (int i = 0; i < args.Length - 1; i++)
        if (args[i] == name) return args[i + 1];
    return null;
}

static void PrintReport(RunReport report)
{
    Console.WriteLine();
    Console.WriteLine("════════════════════════════════════════");
    Console.WriteLine($"  Run ID  : {report.RunId}");
    Console.WriteLine($"  Started : {report.StartedAt}");
    Console.WriteLine($"  Finished: {report.FinishedAt}");
    Console.WriteLine("  ──────────────────────────────────────");
    Console.WriteLine($"  New      : {report.NewCount}");
    Console.WriteLine($"  Updated  : {report.UpdatedCount}");
    Console.WriteLine($"  Unchanged: {report.UnchangedCount}");
    Console.WriteLine($"  Invalid  : {report.InvalidCount}");
    Console.WriteLine($"  Failed   : {report.FailedCount}");
    if (report.FailedUrls.Any())
    {
        Console.WriteLine("  Failed URLs:");
        foreach (var u in report.FailedUrls)
            Console.WriteLine($"    - {u}");
    }
    Console.WriteLine("════════════════════════════════════════");
}
