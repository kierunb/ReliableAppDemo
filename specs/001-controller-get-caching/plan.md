# Implementation Plan: In-Memory Caching for Controller GET Methods (HybridCache)

**Branch**: `001-controller-get-caching` | **Date**: 2026-03-18 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/001-controller-get-caching/spec.md`

## Summary

Add `HybridCache` (`Microsoft.Extensions.Caching.Hybrid`) to the API backend's repository layer to cache all GET-path data — concerts, tickets, users, and search suggestions. `HybridCache` provides two-level caching (L1 in-process memory + L2 via the existing `IDistributedCache`/Redis), stampede protection, and tag-based invalidation — replacing the current hand-rolled `IDistributedCache` get/set logic in `SqlDatabaseConcertRepository` with a simpler, more robust approach.

## Technical Context

**Language/Version**: C# 14 / .NET 8.0 (SDK 8.0.100, `rollForward: latestFeature`)  
**Primary Dependencies**: ASP.NET Core 8.0 MVC + API, EF Core (SQL Server), Microsoft.Extensions.Caching.Hybrid (new), Polly  
**Storage**: SQL Server via EF Core, Azure Blob Storage (ticket images), Azure Cache for Redis (secondary cache)  
**Testing**: XUnit (`Relecloud.Tests` project — currently empty; tests will be added)  
**Target Platform**: Azure App Service (Windows), local development on Windows  
**Project Type**: Two-tier web application (MVC frontend + REST API backend)  
**Performance Goals**: <500 ms p95 for read endpoints; cache hits near-instant (<5 ms)  
**Constraints**: Memory bounded (1 MB max payload, configurable size limit); must not break existing Redis fallback  
**Scale/Scope**: Call center agents (~hundreds concurrent), ~10k concerts dataset

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Status | Evidence |
|-----------|--------|----------|
| **I. Code Quality** | PASS | `HybridCache` is registered via `AddHybridCache()` in `Startup.ConfigureServices()`. Repository layer uses constructor injection. Existing naming conventions (`IConcertRepository`, `SqlDatabaseConcertRepository`) remain unchanged. No new interfaces needed — `HybridCache` is an abstract class injected directly. |
| **II. Testing Standards** | PASS | XUnit tests will verify cache hit/miss behavior and invalidation logic using the built-in in-memory `HybridCache` (no mock needed — `AddHybridCache()` provides a real in-memory implementation for tests). Test names follow `MethodName_StateUnderTest_ExpectedBehavior`. |
| **III. UX Consistency** | PASS | Caching is transparent to the UI layer. No views, pagination, or user-facing behavior changes. HTTP responses and status codes remain identical. |
| **IV. Security** | PASS | Cache keys use internally generated identifiers (concert IDs, user IDs). No user input is used directly as cache keys. Auth requirements on endpoints are unchanged. No secrets involved in caching configuration. |
| **V. Performance Requirements** | PASS | `HybridCache` provides L1 in-process cache for sub-millisecond hits, with L2 Redis fallback for cross-instance consistency. Stampede protection prevents thundering herd on cache miss. Cache TTLs are explicitly configured per entity type. Application Insights telemetry continues to flow through the existing middleware pipeline. |

**New dependency justification**: `Microsoft.Extensions.Caching.Hybrid` is a first-party Microsoft package that supports .NET 8.0+. It replaces hand-rolled `IDistributedCache` get/serialize/set logic with a single `GetOrCreateAsync` call, adds L1 in-memory caching, stampede protection, and tag-based invalidation. The existing `IDistributedCache` (Redis) becomes the L2 backend automatically.

## Project Structure

### Documentation (this feature)

```text
specs/001-controller-get-caching/
├── plan.md              # This file
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/           # Phase 1 output (internal-only; no external contracts)
└── tasks.md             # Phase 2 output (/speckit.tasks command)
```

### Source Code (repository root)

```text
src/
├── Relecloud.Web.CallCenter.Api/
│   ├── Startup.cs                                    # Register HybridCache + configure options
│   ├── Infrastructure/
│   │   └── CacheKeys.cs                              # Extended with new cache key helpers
│   └── Services/
│       └── SqlDatabaseConcertRepository/
│           └── SqlDatabaseConcertRepository.cs        # Refactored to use HybridCache
├── Relecloud.Web.CallCenter/
│   └── (no changes — frontend calls API via HttpClient, caching is backend-only)
├── Relecloud.Web.Models/
│   └── (no changes — shared interfaces remain identical)
└── Relecloud.Tests/
    └── HybridCacheRepositoryTests.cs                  # New: XUnit tests for caching behavior
```

**Structure Decision**: Changes are confined to the API backend (`Relecloud.Web.CallCenter.Api`) and the test project (`Relecloud.Tests`). The frontend and shared models are unaffected because caching is implemented at the repository layer, behind existing interfaces.

## Complexity Tracking

No constitution violations. No complexity justifications needed.
