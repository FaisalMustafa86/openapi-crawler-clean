// Minimal test runner — no external frameworks required.
// Run with: dotnet run --project tests/OpenApiCrawler.Tests
// Exit code 0 = all pass, 1 = failures exist.

using OpenApiCrawler.Services;
using OpenApiCrawler.Utilities;
using OpenApiCrawler.Models;

int passed = 0, failed = 0;

void Assert(string testName, bool condition, string? message = null)
{
    if (condition) { Console.WriteLine($"  [PASS] {testName}"); passed++; }
    else           { Console.WriteLine($"  [FAIL] {testName}{(message is null ? "" : ": " + message)}"); failed++; }
}

void AssertEqual<T>(string testName, T expected, T actual)
    => Assert(testName, Equals(expected, actual), $"expected={expected}, actual={actual}");

// ════════════════════════════════════════════════════════
Console.WriteLine("\n── ContentHasher ──");

var h1 = ContentHasher.Compute("hello world");
var h2 = ContentHasher.Compute("hello world");
var h3 = ContentHasher.Compute("different");

Assert("Same input → same hash",    h1 == h2);
Assert("Different input → different hash", h1 != h3);
Assert("Hash is 16 hex chars", h1.Length == 16 && h1.All(c => "0123456789abcdef".Contains(c)));

// ════════════════════════════════════════════════════════
Console.WriteLine("\n── CatalogStore.BuildId ──");

AssertEqual("Stripe seed URL id",
    "github:stripe/openapi/openapi/spec3.yaml",
    CatalogStore.BuildId("https://raw.githubusercontent.com/stripe/openapi/master/openapi/spec3.yaml"));

AssertEqual("Petstore URL id",
    "github:OAI/OpenAPI-Specification/examples/v3.0/petstore.yaml",
    CatalogStore.BuildId("https://raw.githubusercontent.com/OAI/OpenAPI-Specification/main/examples/v3.0/petstore.yaml"));

// ════════════════════════════════════════════════════════
Console.WriteLine("\n── SpecParser — YAML ──");

const string PetstoreYaml = """
openapi: "3.0.0"
info:
  title: Petstore
  version: "1.0.0"
  description: A sample API
servers:
  - url: https://petstore.example.com/v2
tags:
  - name: pets
paths:
  /pets:
    get:
      summary: List all pets
  /pets/{petId}:
    get:
      summary: Info for a specific pet
""";

var r1 = SpecParser.Parse(PetstoreYaml, "petstore.yaml");
Assert("Valid YAML parses ok",           r1.IsValid);
AssertEqual("Title extracted",           "Petstore", r1.Title);
AssertEqual("API version extracted",     "1.0.0",    r1.ApiVersion);
AssertEqual("OAS version extracted",     "3.0.0",    r1.OasVersion);
AssertEqual("Paths count",               2,          r1.PathsCount);
Assert("Server extracted",               r1.Servers.Any(s => s.Contains("petstore.example.com")));
Assert("Tag extracted",                  r1.Tags.Contains("pets"));

// ════════════════════════════════════════════════════════
Console.WriteLine("\n── SpecParser — Swagger 2.x YAML ──");

const string SwaggerYaml = """
swagger: "2.0"
info:
  title: Simple Swagger
  version: "2.1.0"
host: api.example.com
basePath: /v1
paths:
  /users:
    get:
      summary: List users
  /users/{id}:
    get:
      summary: Get user
  /orders:
    post:
      summary: Create order
""";

var r2 = SpecParser.Parse(SwaggerYaml, "swagger.yaml");
Assert("Swagger 2.x YAML parses ok",       r2.IsValid);
AssertEqual("Swagger title",               "Simple Swagger", r2.Title);
AssertEqual("Swagger OAS version",         "2.0",            r2.OasVersion);
AssertEqual("Swagger paths count",         3,                r2.PathsCount);

// ════════════════════════════════════════════════════════
Console.WriteLine("\n── SpecParser — JSON ──");

const string PetstoreJson = """
{
  "openapi": "3.0.1",
  "info": { "title": "Petstore JSON", "version": "2.0.0", "description": "JSON test" },
  "paths": {
    "/pets":        { "get": {} },
    "/pets/{id}":   { "get": {} },
    "/store/order": { "post": {} }
  },
  "servers": [{ "url": "https://api.example.com" }],
  "tags": [{ "name": "store" }, { "name": "pet" }]
}
""";

var r3 = SpecParser.Parse(PetstoreJson, "openapi.json");
Assert("JSON parses ok",            r3.IsValid);
AssertEqual("JSON title",           "Petstore JSON", r3.Title);
AssertEqual("JSON OAS version",     "3.0.1",         r3.OasVersion);
AssertEqual("JSON paths count",     3,               r3.PathsCount);
Assert("JSON server extracted",     r3.Servers.Contains("https://api.example.com"));
Assert("JSON tags extracted",       r3.Tags.Count == 2);

// ════════════════════════════════════════════════════════
Console.WriteLine("\n── SpecParser — Invalid content ──");

var r4 = SpecParser.Parse("not a spec at all", "openapi.yaml");
Assert("Invalid YAML returns IsValid=false", !r4.IsValid);

var r5 = SpecParser.Parse("{ \"foo\": \"bar\" }", "openapi.json");
Assert("JSON missing info returns IsValid=false", !r5.IsValid);

// ════════════════════════════════════════════════════════
Console.WriteLine("\n── VersionManager ──");

var entry = new CatalogEntry { Id = "test:1", SourceUrl = "https://example.com" };

var change1 = VersionManager.Apply(entry, "hash1", "1.0", "3.0", 5, "My API", null, new(), new(), isNew: true);
Assert("New entry → ChangeKind.New",      change1 == VersionManager.ChangeKind.New);
AssertEqual("Entry hash set",             "hash1", entry.ContentHash);
AssertEqual("History has 1 record",       1,       entry.History.Count);

var change2 = VersionManager.Apply(entry, "hash1", "1.0", "3.0", 5, "My API", null, new(), new(), isNew: false);
Assert("Same hash → Unchanged",           change2 == VersionManager.ChangeKind.Unchanged);
AssertEqual("History still 1 record",     1, entry.History.Count);

var change3 = VersionManager.Apply(entry, "hash2", "2.0", "3.0", 8, "My API v2", null, new(), new(), isNew: false);
Assert("New hash → Updated",              change3 == VersionManager.ChangeKind.Updated);
AssertEqual("History grows to 2",         2, entry.History.Count);
AssertEqual("PathsDelta recorded",        3, entry.History[1].PathsDelta);
AssertEqual("Latest version updated",     "2.0", entry.LatestVersion);

// ════════════════════════════════════════════════════════
Console.WriteLine("\n── CatalogStore round-trip ──");

var tmpPath = Path.GetTempFileName();
try
{
    var log1   = new CrawlerLogger("test", null);
    var store1 = new CatalogStore(tmpPath, log1);
    store1.Load();

    var e1 = new CatalogEntry
    {
        Id            = "github:test/repo/openapi.yaml",
        SourceUrl     = "https://raw.githubusercontent.com/test/repo/main/openapi.yaml",
        Title         = "Test API",
        LatestVersion = "1.0",
        OasVersion    = "3.0.0",
        PathsCount    = 4,
        ContentHash   = "abc123",
        FetchedAt     = DateTime.UtcNow.ToString("o"),
        Status        = "active"
    };
    store1.Upsert(e1);
    store1.Save();

    var store2 = new CatalogStore(tmpPath, log1);
    store2.Load();
    var loaded = store2.Get("github:test/repo/openapi.yaml");

    Assert("Entry persisted and reloaded",   loaded is not null);
    AssertEqual("Title round-trips",          "Test API", loaded?.Title);
    AssertEqual("PathsCount round-trips",     4,          loaded?.PathsCount);
}
finally { File.Delete(tmpPath); }

// ════════════════════════════════════════════════════════
Console.WriteLine();
Console.WriteLine($"Results: {passed} passed, {failed} failed");
Console.WriteLine();

return failed > 0 ? 1 : 0;
