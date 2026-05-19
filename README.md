# OpenAPI Spec Crawler

A .NET 8 console application that discovers, fetches, parses, and catalogs OpenAPI/Swagger specifications from GitHub. It tracks version history across runs and produces a structured `catalog.json`.

---

## Features

- **GitHub Code Search** — automatically discovers `openapi.yaml`, `openapi.json`, `swagger.yaml`, `swagger.json` files across public repos
- **Seed URLs** — a built-in list of well-known specs (Stripe, Twilio, GitHub, Petstore) always crawled first
- **YAML & JSON support** — parses both OpenAPI 3.x and Swagger 2.x formats, no external libraries required
- **Version tracking** — SHA-256 content hashing detects changes; every change appends a history record
- **Retry with backoff** — exponential backoff on failed fetches; marks unreachable specs as `stale`
- **Structured JSON logging** — every log line is a JSON object with `ts`, `run_id`, `level`, and `message`
- **Run report** — summary of new / updated / unchanged / failed / invalid specs printed at the end of each run
- **Zero external dependencies** — uses only the .NET 8 BCL (`System.Text.Json`, `HttpClient`, `SHA256`)

---

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8)
- A GitHub Personal Access Token ([create one here](https://github.com/settings/tokens)) — needed for GitHub Code Search (unauthenticated requests are heavily rate-limited)

---

## Quick Start

```bash
# Clone the repo
git clone https://github.com/YOUR_USERNAME/openapi-crawler.git
cd openapi-crawler

# Run with your token
dotnet run --project src/OpenApiCrawler.App -- --token ghp_YOUR_TOKEN_HERE

# Or set it as an environment variable
export GITHUB_TOKEN=ghp_YOUR_TOKEN_HERE
dotnet run --project src/OpenApiCrawler.App
```

After the run you'll find:
- **`catalog.json`** — the full spec catalog
- **`crawler.log`** — structured JSON log of the run

---

## CLI Options

| Option | Environment Variable | Default | Description |
|---|---|---|---|
| `--token <token>` | `GITHUB_TOKEN` | *(none)* | GitHub Personal Access Token |
| `--max-specs <n>` | `MAX_SPECS` | `50` | Max specs to ingest per run |
| `--catalog <path>` | `CATALOG_PATH` | `catalog.json` | Output catalog file path |
| `--log <path>` | `LOG_PATH` | `crawler.log` | Structured log file path |
| `--help` | | | Show help |

**Examples:**

```bash
# Ingest 20 specs, save to a custom path
dotnet run --project src/OpenApiCrawler.App -- --token ghp_xxx --max-specs 20 --catalog output/catalog.json

# Using environment variables
GITHUB_TOKEN=ghp_xxx MAX_SPECS=10 dotnet run --project src/OpenApiCrawler.App
```

---

## catalog.json Schema

Each entry in the catalog array has:

```jsonc
{
  "id": "github:stripe/openapi/openapi/spec3.yaml",   // stable unique ID derived from URL
  "source_url": "https://raw.githubusercontent.com/...",
  "title": "Stripe API",
  "oas_version": "3.0.0",                              // openapi: or swagger: field
  "latest_version": "2024-04-10",                      // info.version field
  "paths_count": 312,
  "description": "The Stripe REST API...",
  "servers": ["https://api.stripe.com"],
  "tags": ["Account", "Billing", ...],
  "content_hash": "a3f1bc2d9e4f0012",                  // first 16 hex chars of SHA-256
  "fetched_at": "2024-05-19T10:23:44Z",
  "status": "active",                                  // active | stale | invalid
  "history": [                                         // one record per detected change
    {
      "version": "2024-01-15",
      "hash": "prev_hash",
      "paths_delta": 5,                                // paths added/removed vs previous
      "recorded_at": "2024-05-01T09:00:00Z"
    }
  ]
}
```

---

## Running Tests

```bash
dotnet run --project tests/OpenApiCrawler.Tests
```

All 36 tests should pass. The test suite covers:

- `ContentHasher` — determinism and output format
- `CatalogStore.BuildId` — stable ID derivation from URLs
- `SpecParser` — YAML (OpenAPI 3.x, Swagger 2.x) and JSON parsing, invalid input handling
- `VersionManager` — new / updated / unchanged detection, history appending, delta calculation
- `CatalogStore` — full save/load round-trip

---

## Project Structure

```
openapi-crawler/
├── src/
│   └── OpenApiCrawler.App/
│       ├── Models/
│       │   ├── CatalogEntry.cs       # Data model for catalog entries + history
│       │   ├── CrawlerConfig.cs      # All runtime configuration
│       │   └── RunReport.cs          # Per-run summary stats
│       ├── Services/
│       │   ├── CatalogStore.cs       # Read/write catalog.json
│       │   ├── CrawlerOrchestrator.cs# Main crawl loop
│       │   ├── GitHubDiscoveryService.cs # GitHub Code Search API
│       │   ├── SpecFetcher.cs        # HTTP fetch with retry/backoff
│       │   ├── SpecParser.cs         # YAML + JSON spec parser
│       │   └── VersionManager.cs     # Change detection + history
│       ├── Utilities/
│       │   ├── ContentHasher.cs      # SHA-256 fingerprinting
│       │   └── CrawlerLogger.cs      # Structured JSON logger
│       └── Program.cs                # Entry point, CLI arg parsing
└── tests/
    └── OpenApiCrawler.Tests/
        └── Program.cs                # 36 unit tests (no external framework)
```

---

## Design Decisions

**No external NuGet packages** — The only dependencies are built into .NET 8: `System.Text.Json` for JSON, `HttpClient` for HTTP, and `SHA256` from `System.Security.Cryptography`. This means zero dependency management issues.

**Lightweight YAML parser** — Rather than pulling in a full YAML library, `SpecParser` uses a line-scanner that extracts exactly the fields needed (title, version, paths, servers, tags). This is sufficient for the top-level structure of any well-formed OpenAPI spec.

**Content-hash versioning** — ETags aren't always available, so every spec is fingerprinted with SHA-256. If the hash hasn't changed since the last run, the spec is skipped — making re-runs fast and idempotent.

**Stable IDs** — Catalog IDs are derived from the spec URL (branch segment stripped), so the same spec always maps to the same ID across runs even if the branch name changes.
