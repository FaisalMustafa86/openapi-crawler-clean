using System.Text.Json;

namespace OpenApiCrawler.Utilities;

/// <summary>
/// Writes structured JSON log lines to both stdout and a log file.
/// Each line is a self-contained JSON object.
/// </summary>
public class CrawlerLogger
{
    private readonly string _runId;
    private readonly string? _logPath;
    private static readonly JsonSerializerOptions _opts = new() { WriteIndented = false };

    public CrawlerLogger(string runId, string? logPath = null)
    {
        _runId = runId;
        _logPath = logPath;
    }

    public void Info(string message, object? extra = null)  => Write("INFO",  message, extra);
    public void Warn(string message, object? extra = null)  => Write("WARN",  message, extra);
    public void Error(string message, object? extra = null) => Write("ERROR", message, extra);

    private void Write(string level, string message, object? extra)
    {
        var entry = new Dictionary<string, object?>
        {
            ["ts"]      = DateTime.UtcNow.ToString("o"),
            ["run_id"]  = _runId,
            ["level"]   = level,
            ["message"] = message
        };

        if (extra is not null)
            entry["extra"] = extra;

        var line = JsonSerializer.Serialize(entry, _opts);
        Console.WriteLine(line);

        if (_logPath is not null)
        {
            try { File.AppendAllText(_logPath, line + Environment.NewLine); }
            catch { /* don't crash the crawler if logging fails */ }
        }
    }
}
