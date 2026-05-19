using System.Text.Json.Serialization;

namespace OpenApiCrawler.Models;

/// <summary>
/// Represents a single OpenAPI spec in the catalog.
/// </summary>
public class CatalogEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("source_url")]
    public string SourceUrl { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("oas_version")]
    public string OasVersion { get; set; } = string.Empty;

    [JsonPropertyName("latest_version")]
    public string LatestVersion { get; set; } = string.Empty;

    [JsonPropertyName("paths_count")]
    public int PathsCount { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("servers")]
    public List<string> Servers { get; set; } = new();

    [JsonPropertyName("tags")]
    public List<string> Tags { get; set; } = new();

    [JsonPropertyName("content_hash")]
    public string ContentHash { get; set; } = string.Empty;

    [JsonPropertyName("fetched_at")]
    public string FetchedAt { get; set; } = string.Empty;

    /// <summary>active | stale | invalid</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = "active";

    [JsonPropertyName("history")]
    public List<HistoryEntry> History { get; set; } = new();
}

public class HistoryEntry
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("hash")]
    public string Hash { get; set; } = string.Empty;

    [JsonPropertyName("paths_delta")]
    public int PathsDelta { get; set; }

    [JsonPropertyName("recorded_at")]
    public string RecordedAt { get; set; } = string.Empty;
}
