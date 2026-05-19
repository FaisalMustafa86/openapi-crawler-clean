using System.Security.Cryptography;
using System.Text;

namespace OpenApiCrawler.Utilities;

/// <summary>
/// Produces a short SHA-256 hex fingerprint of raw spec content.
/// Used to detect changes between crawl runs.
/// </summary>
public static class ContentHasher
{
    /// <summary>Returns the first 16 hex characters of the SHA-256 of <paramref name="content"/>.</summary>
    public static string Compute(string content)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(content));
        return Convert.ToHexString(bytes)[..16].ToLowerInvariant();
    }
}
