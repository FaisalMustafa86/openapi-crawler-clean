namespace OpenApiCrawler.Models;

/// <summary>
/// Summary produced at the end of every crawl run.
/// </summary>
public class RunReport
{
    public string RunId { get; set; } = string.Empty;
    public string StartedAt { get; set; } = string.Empty;
    public string FinishedAt { get; set; } = string.Empty;
    public int NewCount { get; set; }
    public int UpdatedCount { get; set; }
    public int UnchangedCount { get; set; }
    public int FailedCount { get; set; }
    public int InvalidCount { get; set; }
    public List<string> FailedUrls { get; set; } = new();
}
