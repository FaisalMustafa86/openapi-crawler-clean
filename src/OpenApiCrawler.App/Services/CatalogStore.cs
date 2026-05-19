using System.Text.Json;
using OpenApiCrawler.Models;
using OpenApiCrawler.Utilities;

namespace OpenApiCrawler.Services;

/// <summary>
/// Reads and writes the persisted catalog.json file.
/// Provides lookup by ID and upsert semantics.
/// </summary>
public class CatalogStore
{
    private readonly string _path;
    private readonly CrawlerLogger _log;
    private Dictionary<string, CatalogEntry> _entries = new();

    private static readonly JsonSerializerOptions _writeOpts = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly JsonSerializerOptions _readOpts = new()
    {
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        PropertyNameCaseInsensitive = true
    };

    public CatalogStore(string path, CrawlerLogger log)
    {
        _path = path;
        _log  = log;
    }

    /// <summary>Load existing catalog from disk (no-op if file doesn't exist).</summary>
    public void Load()
    {
        if (!File.Exists(_path))
        {
            _log.Info("No existing catalog found, starting fresh", new { path = _path });
            return;
        }

        try
        {
            var json = File.ReadAllText(_path);
            // Parse entry-by-entry so one bad entry doesn't wipe the whole catalog
            using var doc = JsonDocument.Parse(json);
            var loaded = 0; var skipped = 0;
            foreach (var element in doc.RootElement.EnumerateArray())
            {
                try
                {
                    var entry = JsonSerializer.Deserialize<CatalogEntry>(element.GetRawText(), _readOpts);
                    if (entry is not null && !string.IsNullOrEmpty(entry.Id))
                    { _entries[entry.Id] = entry; loaded++; }
                }
                catch { skipped++; }
            }
            _log.Info("Catalog loaded", new { path = _path, count = loaded, skipped });
        }
        catch (Exception ex)
        {
            _log.Error("Failed to load catalog, starting fresh", new { error = ex.Message });
            _entries = new();
        }
    }

    /// <summary>Persist catalog to disk.</summary>
    public void Save()
    {
        var list = _entries.Values.OrderBy(e => e.Id).ToList();
        var json = JsonSerializer.Serialize(list, _writeOpts);
        File.WriteAllText(_path, json);
        _log.Info("Catalog saved", new { path = _path, count = list.Count });
    }

    public CatalogEntry? Get(string id) =>
        _entries.TryGetValue(id, out var e) ? e : null;

    public void Upsert(CatalogEntry entry) =>
        _entries[entry.Id] = entry;

    public IReadOnlyCollection<CatalogEntry> All() => _entries.Values;

    /// <summary>Derives a stable catalog ID from a raw-content URL.</summary>
    public static string BuildId(string rawUrl)
    {
        // e.g. https://raw.githubusercontent.com/stripe/openapi/master/openapi/spec3.yaml
        //   →  github:stripe/openapi/openapi/spec3.yaml
        var uri  = new Uri(rawUrl);
        var path = uri.AbsolutePath.TrimStart('/');
        // Remove the branch segment (3rd path component)
        var parts = path.Split('/');
        if (parts.Length > 3)
        {
            // parts: owner / repo / branch / ...rest
            var withoutBranch = new[] { parts[0], parts[1] }.Concat(parts.Skip(3));
            return "github:" + string.Join("/", withoutBranch);
        }
        return "github:" + path;
    }
}
