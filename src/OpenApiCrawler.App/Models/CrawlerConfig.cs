namespace OpenApiCrawler.Models;

/// <summary>
/// All tunable settings for the crawler — loaded from env vars or CLI args.
/// </summary>
public class CrawlerConfig
{
    /// <summary>GitHub personal access token (raises rate limit from 10 → 30 req/min).</summary>
    public string GitHubToken { get; set; } = string.Empty;

    /// <summary>Maximum number of specs to ingest in one run.</summary>
    public int MaxSpecs { get; set; } = 50;

    /// <summary>Path to the catalog JSON file.</summary>
    public string CatalogPath { get; set; } = "catalog.json";

    /// <summary>Path to the structured log file.</summary>
    public string LogPath { get; set; } = "crawler.log";

    /// <summary>Optional hard-coded seed URLs to crawl first.</summary>
    public List<string> SeedUrls { get; set; } = new()
    {
        "https://raw.githubusercontent.com/stripe/openapi/master/openapi/spec3.yaml",
        "https://raw.githubusercontent.com/twilio/twilio-oai/main/spec/yaml/twilio_api_v2010.yaml",
        "https://raw.githubusercontent.com/APIs-guru/openapi-directory/main/APIs/github.com/v3/openapi.yaml",
        "https://raw.githubusercontent.com/OAI/OpenAPI-Specification/main/examples/v3.0/petstore.yaml",
        "https://raw.githubusercontent.com/OAI/OpenAPI-Specification/main/examples/v2.0/yaml/petstore.yaml"
    };

    /// <summary>Number of retries before marking a spec as stale.</summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>Base delay (ms) for exponential backoff.</summary>
    public int RetryBaseDelayMs { get; set; } = 500;
}
