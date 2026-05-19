using System.Text.Json;

namespace OpenApiCrawler.Services;

/// <summary>
/// Parses OpenAPI 2.x (Swagger) and 3.x specs from YAML or JSON.
/// Uses System.Text.Json for JSON; a lightweight line-scanner for YAML.
/// </summary>
public static class SpecParser
{
    public record ParseResult(
        bool IsValid,
        string Title,
        string ApiVersion,
        string OasVersion,
        string? Description,
        int PathsCount,
        List<string> Servers,
        List<string> Tags,
        string? ErrorMessage = null
    );

    public static ParseResult Parse(string rawContent, string sourceUrl)
    {
        var isYaml = sourceUrl.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)
                  || sourceUrl.EndsWith(".yml",  StringComparison.OrdinalIgnoreCase);
        try   { return isYaml ? ParseYaml(rawContent) : ParseJson(rawContent); }
        catch (Exception ex) { return Invalid($"Parse error: {ex.Message}"); }
    }

    // ── JSON ──────────────────────────────────────────────────────────────

    private static ParseResult ParseJson(string content)
    {
        using var doc = JsonDocument.Parse(content);
        var root = doc.RootElement;

        var oasVersion = GetJsonString(root, "openapi") ?? GetJsonString(root, "swagger") ?? "unknown";

        if (!root.TryGetProperty("info", out var info))
            return Invalid("Missing 'info' object");

        var title      = GetJsonString(info, "title")       ?? "(untitled)";
        var apiVersion = GetJsonString(info, "version")     ?? "unknown";
        var desc       = GetJsonString(info, "description");

        var pathsCount = root.TryGetProperty("paths", out var paths)
            ? paths.EnumerateObject().Count() : 0;

        var servers = new List<string>();
        if (root.TryGetProperty("servers", out var srvArray))
            foreach (var s in srvArray.EnumerateArray())
                if (s.TryGetProperty("url", out var u))
                    servers.Add(u.GetString() ?? "");

        if (!servers.Any())
        {
            var host     = GetJsonString(root, "host");
            var basePath = GetJsonString(root, "basePath") ?? "/";
            if (host is not null) servers.Add($"https://{host}{basePath}");
        }

        var tags = new List<string>();
        if (root.TryGetProperty("tags", out var tagsArray))
            foreach (var t in tagsArray.EnumerateArray())
                if (t.TryGetProperty("name", out var n))
                    tags.Add(n.GetString() ?? "");

        return new ParseResult(true, title, apiVersion, oasVersion, desc, pathsCount, servers, tags);
    }

    // ── YAML ──────────────────────────────────────────────────────────────

    private static ParseResult ParseYaml(string content)
    {
        var lines = content.Split('\n');

        var oasVersion = YamlScalar(lines, "openapi") ?? YamlScalar(lines, "swagger") ?? "unknown";
        var title      = YamlScalarUnder(lines, "info", "title")   ?? "(untitled)";
        var apiVersion = YamlScalarUnder(lines, "info", "version") ?? "unknown";
        var desc       = YamlScalarUnder(lines, "info", "description");
        var pathsCount = CountYamlKeys(lines, "paths");
        var servers    = ExtractYamlListField(lines, "servers", "url");
        var tags       = ExtractYamlListField(lines, "tags",    "name");

        if (title == "(untitled)" && oasVersion == "unknown")
            return Invalid("Could not find OpenAPI/Swagger markers in YAML");

        return new ParseResult(true, title, apiVersion, oasVersion, desc, pathsCount, servers, tags);
    }

    // ── YAML helpers ──────────────────────────────────────────────────────

    /// Top-level scalar:  openapi: "3.0.0"
    public static string? YamlScalar(string[] lines, string key)
    {
        var prefix = key + ":";
        foreach (var raw in lines)
        {
            var line = raw.TrimStart();
            if (!line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var val = line[prefix.Length..].Trim().Trim('"', '\'');
            return val.Length == 0 ? null : val;
        }
        return null;
    }

    /// Scalar nested one level: info → title
    public static string? YamlScalarUnder(string[] lines, string parent, string child)
    {
        bool inParent    = false;
        int  parentIndent = -1;

        foreach (var raw in lines)
        {
            if (raw.Trim().Length == 0) continue;
            int indent  = raw.Length - raw.TrimStart().Length;
            var trimmed = raw.TrimStart();

            if (!inParent)
            {
                if (trimmed.StartsWith(parent + ":", StringComparison.OrdinalIgnoreCase) && indent == 0)
                { inParent = true; parentIndent = indent; }
                continue;
            }

            if (indent <= parentIndent && !trimmed.StartsWith("#")) { inParent = false; continue; }

            var childPrefix = child + ":";
            if (trimmed.StartsWith(childPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var val = trimmed[childPrefix.Length..].Trim().Trim('"', '\'');
                return val.Length == 0 || val == "|" || val == ">" ? null : val;
            }
        }
        return null;
    }

    /// Count direct child keys inside a YAML block (e.g. path entries under `paths:`).
    public static int CountYamlKeys(string[] lines, string blockKey)
    {
        bool inBlock    = false;
        int  blockIndent = -1;
        int  childIndent = -1;
        int  count      = 0;

        foreach (var raw in lines)
        {
            if (raw.Trim().Length == 0 || raw.TrimStart().StartsWith("#")) continue;
            int indent  = raw.Length - raw.TrimStart().Length;
            var trimmed = raw.TrimStart();

            if (!inBlock)
            {
                if (trimmed.StartsWith(blockKey + ":", StringComparison.OrdinalIgnoreCase) && indent == 0)
                { inBlock = true; blockIndent = indent; }
                continue;
            }

            if (indent <= blockIndent && !trimmed.StartsWith("-")) break;

            if (childIndent == -1 && indent > blockIndent) childIndent = indent;

            if (childIndent != -1 && indent == childIndent && trimmed.Contains(":"))
                count++;
        }
        return count;
    }

    /// Extract a named field from list items under a block key.
    /// e.g. servers → url  or  tags → name
    /// Handles both:
    ///   - url: https://...        (field on same line as dash)
    ///   - name: pets
    public static List<string> ExtractYamlListField(string[] lines, string blockKey, string field)
    {
        var result   = new List<string>();
        bool inBlock = false;
        int  blockIndent = -1;

        foreach (var raw in lines)
        {
            if (raw.Trim().Length == 0 || raw.TrimStart().StartsWith("#")) continue;
            int indent  = raw.Length - raw.TrimStart().Length;
            var trimmed = raw.TrimStart();

            if (!inBlock)
            {
                if (trimmed.StartsWith(blockKey + ":", StringComparison.OrdinalIgnoreCase) && indent == 0)
                { inBlock = true; blockIndent = indent; }
                continue;
            }

            // Left the block
            if (indent <= blockIndent && !trimmed.StartsWith("-")) break;

            // Strip leading dash+space if present: "- url: x" → "url: x"
            var effective = trimmed.StartsWith("- ") ? trimmed[2..].TrimStart() : trimmed;

            var fieldPrefix = field + ":";
            if (effective.StartsWith(fieldPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var val = effective[fieldPrefix.Length..].Trim().Trim('"', '\'');
                if (val.Length > 0) result.Add(val);
            }
        }
        return result;
    }

    // ── Utils ─────────────────────────────────────────────────────────────

    private static string? GetJsonString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    private static ParseResult Invalid(string reason) =>
        new(false, string.Empty, string.Empty, string.Empty, null, 0, new(), new(), reason);
}
