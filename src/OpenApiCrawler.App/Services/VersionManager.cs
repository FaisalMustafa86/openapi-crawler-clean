using OpenApiCrawler.Models;
using OpenApiCrawler.Utilities;

namespace OpenApiCrawler.Services;

/// <summary>
/// Decides whether a spec has changed compared to its catalog entry,
/// and appends a history record when it has.
/// </summary>
public static class VersionManager
{
    public enum ChangeKind { New, Updated, Unchanged }

    /// <summary>
    /// Compares incoming parsed data with the existing catalog entry.
    /// Returns the change kind and mutates <paramref name="entry"/> in place.
    /// </summary>
    public static ChangeKind Apply(
        CatalogEntry entry,
        string newHash,
        string newApiVersion,
        string newOasVersion,
        int newPathsCount,
        string newTitle,
        string? newDescription,
        List<string> newServers,
        List<string> newTags,
        bool isNew)
    {
        var now = DateTime.UtcNow.ToString("o");

        if (isNew)
        {
            entry.ContentHash   = newHash;
            entry.LatestVersion = newApiVersion;
            entry.OasVersion    = newOasVersion;
            entry.PathsCount    = newPathsCount;
            entry.Title         = newTitle;
            entry.Description   = newDescription;
            entry.Servers       = newServers;
            entry.Tags          = newTags;
            entry.FetchedAt     = now;
            entry.Status        = "active";
            entry.History       = new List<HistoryEntry>
            {
                new()
                {
                    Version    = newApiVersion,
                    Hash       = newHash,
                    PathsDelta = newPathsCount, // first entry: full count as delta
                    RecordedAt = now
                }
            };
            return ChangeKind.New;
        }

        // Already in catalog — check for changes
        bool hashChanged    = !string.Equals(entry.ContentHash, newHash, StringComparison.OrdinalIgnoreCase);
        bool versionChanged = !string.Equals(entry.LatestVersion, newApiVersion, StringComparison.Ordinal);

        if (!hashChanged && !versionChanged)
            return ChangeKind.Unchanged;

        // Something changed — append history and update
        int delta = newPathsCount - entry.PathsCount;

        entry.History.Add(new HistoryEntry
        {
            Version    = entry.LatestVersion,   // archive the OLD version
            Hash       = entry.ContentHash,
            PathsDelta = delta,
            RecordedAt = now
        });

        entry.ContentHash   = newHash;
        entry.LatestVersion = newApiVersion;
        entry.OasVersion    = newOasVersion;
        entry.PathsCount    = newPathsCount;
        entry.Title         = newTitle;
        entry.Description   = newDescription;
        entry.Servers       = newServers;
        entry.Tags          = newTags;
        entry.FetchedAt     = now;
        entry.Status        = "active";

        return ChangeKind.Updated;
    }
}
