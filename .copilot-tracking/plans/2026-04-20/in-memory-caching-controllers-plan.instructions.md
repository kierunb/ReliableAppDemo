---
applyTo: '.copilot-tracking/changes/2026-04-20/in-memory-caching-controllers-changes.md'
---
<!-- markdownlint-disable-file -->
# Implementation Plan: In-Memory Caching for Controller GET Methods

## Overview

Add in-memory caching to every cacheable GET action across `Relecloud.Web.CallCenter` (MVC frontend) and `Relecloud.Web.CallCenter.Api` (REST API) using a shared `IGetEndpointCache` abstraction backed by `Microsoft.Extensions.Caching.Hybrid` (L1 only), complemented by `[OutputCache]` policies for anonymous public frontend GETs.

## Objectives

### User Requirements

* Add in-memory caching to every GET method in every controller across both web projects — Source: User prompt and `.copilot-tracking/research/2026-04-20/in-memory-caching-controllers-research.md` §"Task Implementation Requests".
* Use one popular, production-ready in-memory caching approach with rationale and code samples — Source: same research §"Scope and Success Criteria".

### Derived Objectives

* Preserve the project's conditional Mock↔Real DI pattern by registering a `NoOpGetEndpointCache` when `App:Cache:Enabled = false` — Derived from: `.github/copilot-instructions.md` §"Conditional service registration" and Startup.cs patterns in both projects.
* Centralize cache keys and tags in `CacheKeys` so write-side invalidation stays close to existing precedent (`SqlDatabaseConcertRepository` already evicts `CacheKeys.UpcomingConcerts` on Create/Update/Delete) — Derived from: research §"Project Conventions" and `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs` lines 26-50.
* Skip caching for user-session, admin form, and binary endpoints to avoid serving stale or sensitive data under shared keys — Derived from: research §"GET Endpoint Inventory".
* Avoid double-caching on `GetUpcomingConcertsAsync` (already cached at the repository layer) by leaving that endpoint to the existing repo-layer cache — Derived from: see Planning Log DD-01.
* Add minimal hit/miss telemetry so cache effectiveness is observable in App Insights — Derived from: research §"Implementation Details" telemetry note.

## Context Summary

### Project Files

* src/Relecloud.Web.CallCenter/Startup.cs — DI registration site for frontend; conditional Mock↔Real services already follow the target pattern.
* src/Relecloud.Web.CallCenter.Api/Startup.cs — DI registration site for API; `AddDistributedSession` shows existing Redis-vs-in-memory conditional registration.
* src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs — Cache-key constants; currently only `UpcomingConcerts` and `ConcertIdServiceMap`.
* src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs lines 24-89 — Existing cache-aside precedent and invalidation pattern to mirror.
* src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs — Five actions: GET by id, GET upcoming (`IAsyncEnumerable`), GET by ids (`IAsyncEnumerable`), POST/PUT/DELETE writes.
* src/Relecloud.Web.CallCenter.Api/Controllers/TicketController.cs — GET single ticket, GET-for-user (paged), POST Purchase write.
* src/Relecloud.Web.CallCenter.Api/Controllers/UserController.cs — GET user by id, PATCH create-or-update.
* src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs — Index, Details, Edit (admin), Search, Suggest, Create/Edit/Delete writes.
* src/Relecloud.Web.CallCenter/Controllers/TicketController.cs — Index (user-specific).
* src/Relecloud.Web.CallCenter/Controllers/CartController.cs and HomeController.cs and ImageController.cs — Skip per inventory (session, static, binary).
* src/Relecloud.Web.Models/Relecloud.Web.Models.csproj — Shared library where the cache abstraction lives.
* src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj — Add `Microsoft.Extensions.Caching.Hybrid` package.
* src/Relecloud.Web.CallCenter/Relecloud.Web.CallCenter.csproj — Add `Microsoft.Extensions.Caching.Hybrid` package; `net8.0-windows` target.
* src/Relecloud.Tests/Relecloud.Tests.csproj — Greenfield test project; cache-key and invalidation tests added here.

### References

* .copilot-tracking/research/2026-04-20/in-memory-caching-controllers-research.md — Primary research, comparison matrix, code samples, full endpoint inventory.
* .copilot-tracking/research/subagents/2026-04-20/codebase-controllers-survey.md — Subagent codebase survey.
* .copilot-tracking/research/subagents/2026-04-20/caching-libraries-comparison.md — Library comparison matrix.
* .copilot-tracking/research/subagents/2026-04-20/caching-best-practices.md — Stampede, keying, eviction guidance.
* https://learn.microsoft.com/aspnet/core/performance/caching/hybrid — `HybridCache` API.
* https://learn.microsoft.com/aspnet/core/performance/caching/output — `[OutputCache]` middleware.
* https://learn.microsoft.com/azure/architecture/patterns/cache-aside — Cache-aside pattern.

### Standards References

* .github/copilot-instructions.md — Conditional service registration, naming, configuration keys, result wrapper pattern.
* .github/instructions/csharp.instructions.md — C# style.
* .github/instructions/aspnet-rest-apis.instructions.md — REST API conventions.
* .github/instructions/dotnet-architecture-good-practices.instructions.md — DDD/SOLID.
* .github/skills/csharp-docs/SKILL.md — XML doc comments on public types.
* .github/skills/csharp-xunit/SKILL.md — XUnit test patterns.

## Implementation Checklist

### [ ] Implementation Phase 1: Shared cache abstraction in Relecloud.Web.Models

<!-- parallelizable: false -->

* [ ] Step 1.1: Add `Microsoft.Extensions.Caching.Hybrid` package reference to `src/Relecloud.Web.Models/Relecloud.Web.Models.csproj`
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 14-26)
* [ ] Step 1.2: Create `IGetEndpointCache` interface with XML doc comments
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 28-44)
* [ ] Step 1.3: Create `HybridGetEndpointCache` implementation
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 46-60)
* [ ] Step 1.4: Create `NoOpGetEndpointCache` implementation
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 62-72)
* [ ] Step 1.5: Build the Models project to validate compilation
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 74-80)

### [ ] Implementation Phase 2: API project — DI registration and cache keys

<!-- parallelizable: false -->

* [ ] Step 2.1: Add `Microsoft.Extensions.Caching.Hybrid` package to `Relecloud.Web.CallCenter.Api.csproj`
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 84-94)
* [ ] Step 2.2: Add `AddGetEndpointCache(...)` private method in `Startup.cs` and call it from `ConfigureServices`
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 96-118)
* [ ] Step 2.3: Extend `Infrastructure/CacheKeys.cs` with versioned key helpers and tag constants
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 120-148)
* [ ] Step 2.4: Add `App:Cache` section to `appsettings.json` and `appsettings.Development.json`
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 150-166)
* [ ] Step 2.5: Run `buildapi` task to validate
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 168-172)

### [ ] Implementation Phase 3: API controllers — wrap GET actions and invalidate on writes

<!-- parallelizable: false -->

* [ ] Step 3.1: Wrap `ConcertController.GetAsync(int id)` with `IGetEndpointCache.GetOrCreateAsync` (5-min TTL, tags `concerts`, `concert:{id}`); preserve live `NumberOfTicketsForSale` post-processing AFTER the cache hit
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 176-202)
* [ ] Step 3.2: Materialize and wrap `ConcertController.GetConcertsByIdAsync` (`IAsyncEnumerable` → `List`, 5-min TTL, tag `concerts`, key includes normalized id list)
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 204-226)
* [ ] Step 3.3: Leave `ConcertController.GetUpcomingConcertsAsync` UN-wrapped at the controller layer (already cached at repository); add code comment explaining the deferral and link to follow-on item WI-02
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 228-242)
* [ ] Step 3.4: Add `IGetEndpointCache` invalidation calls in `CreateAsync`, `UpdateAsync`, `DeleteAsync` — `RemoveByTagAsync("concerts")` plus `RemoveByTagAsync(ConcertTag(id))` for update/delete
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 244-272)
* [ ] Step 3.5: Wrap `TicketController.GetAsync(int id)` (1-min TTL, tag `ticket:{id}`); SKIP only if research deems too low-value — the current decision is to cache for short TTL since auth check happens before the action
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 274-292)
* [ ] Step 3.6: Wrap `TicketController.GetAllTicketsAsync(string userId, ...)` at `GET /api/Ticket/ForUser/{userId}` (2-min TTL, key includes userId+skip+take, tag `tickets:{userId}`)
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 294-318)
* [ ] Step 3.7: In `TicketController.PurchaseTicketsAsync`, call `RemoveByTagAsync(TicketsTag(userId))` and `RemoveByTagAsync("concerts")` after a successful purchase (availability changed)
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 320-340)
* [ ] Step 3.8: Wrap `UserController.GetAsync(string id)` (5-min TTL, tag `user:{id}`); invalidate in `CreateOrUpdateUserAsync` after success
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 342-368)
* [ ] Step 3.9: Skip `ImageController` (binary, low repeat) and document the skip in code comment
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 370-378)
* [ ] Step 3.10: Wrap `SearchController.SuggestConcertsAsync(string query)` (5-min TTL, key includes normalized query, tag `concerts`); skip when query is null/empty
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 380-398)
* [ ] Step 3.11: Run `buildapi` task to validate API compiles
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 400-404)

### [ ] Implementation Phase 4: Frontend project — DI registration, OutputCache policies, and GET wrapping

<!-- parallelizable: false -->

* [ ] Step 4.1: Add `Microsoft.Extensions.Caching.Hybrid` package to `Relecloud.Web.CallCenter.csproj`
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 388-396)
* [ ] Step 4.2: Add `AddGetEndpointCache(...)` and `AddOutputCacheServices(...)` private methods to `Startup.cs`; wire `app.UseOutputCache()` between `UseRouting` and endpoint mapping in `Configure`
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 398-432)
* [ ] Step 4.3: Add `App:Cache` section to frontend `appsettings.json` and `appsettings.Development.json`
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 434-450)
* [ ] Step 4.4: Add a frontend-local `Infrastructure/CacheKeys.cs` mirroring the API helpers used by the frontend (concerts, tickets, search)
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 452-470)
* [ ] Step 4.5: Wrap `ConcertController.Index` (10-min TTL, tag `concerts`) and apply `[OutputCache(PolicyName = "ConcertList")]`
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 472-490)
* [ ] Step 4.6: Wrap `ConcertController.Details(int id)` (5-min TTL, tags `concerts`, `concert:{id}`) and apply `[OutputCache(PolicyName = "ConcertDetails")]`; only cache the visible-concert path
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 492-516)
* [ ] Step 4.7: Wrap `ConcertController.Search(SearchRequest request)` (2-min TTL, key includes normalized query/page/pageSize, tag `concerts`)
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 518-540)
* [ ] Step 4.8: Wrap `ConcertController.Suggest(string query)` (5-min TTL, key includes normalized query, tag `concerts`)
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 542-558)
* [ ] Step 4.9: Skip `ConcertController.Edit/Create/Delete (HttpGet admin form)` — document with comment
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 560-568)
* [ ] Step 4.10: After successful `Create/Edit/DeleteConfirmed`, call `IGetEndpointCache.RemoveByTagAsync("concerts")` and (for edit/delete) `RemoveByTagAsync($"concert:{id}")`, plus `EvictByTagAsync` on `IOutputCacheStore` for `concerts`
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 570-602)
* [ ] Step 4.11: Wrap `TicketController.Index` (2-min TTL, key `Tickets(userId, currentPage)`, tag `tickets:{userId}`)
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 604-624)
* [ ] Step 4.12: Apply `[OutputCache(PolicyName = "Home")]` (10-min TTL, no vary-by) to `HomeController.Index`; explicitly leave `HomeController.Error`, `CartController`, `ImageController`, and `AccountController` un-cached with documenting comments
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 626-650)
* [ ] Step 4.13: Run `buildweb` task to validate frontend compiles
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 638-642)

### [ ] Implementation Phase 5: Telemetry and tests

<!-- parallelizable: false -->

<!-- Reason: Step 5.1 modifies HybridGetEndpointCache (created in Phase 1) and Step 5.3 depends on Phase 3 controllers; running in parallel would risk merge conflicts and missing dependencies. -->

* [ ] Step 5.1: Add a `CacheTelemetry` static class in `Relecloud.Web.Models/Caching` exposing a `Meter` named `Relecloud.Cache` with `cache.hit`, `cache.miss`, `cache.eviction` counters; instrument `HybridGetEndpointCache.GetOrCreateAsync` with a try/factory wrapper to count hits vs misses
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 646-684)
* [ ] Step 5.2: Add `CacheKeysTests` and `NoOpGetEndpointCacheTests` to `src/Relecloud.Tests` — cover key formatting, tag constants, no-op pass-through behavior
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 686-712)
* [ ] Step 5.3: Add a controller integration test for `ConcertController.GetAsync` proving cache hit on second call (using a counting mock repository)
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 714-740)

### [ ] Implementation Phase 6: Full validation

<!-- parallelizable: false -->

* [ ] Step 6.1: Run `dotnet build src/Relecloud.sln` and address compile errors
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 744-750)
* [ ] Step 6.2: Run `dotnet test src/Relecloud.Tests/Relecloud.Tests.csproj` and address minor failures
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 752-758)
* [ ] Step 6.3: Manual smoke test with `App:Cache:Enabled=false` to confirm `NoOpGetEndpointCache` path works (parity with current behavior)
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 760-768)
* [ ] Step 6.4: Document blocking issues and recommend follow-up planning if non-trivial fixes are required
  * Details: .copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md (Lines 770-776)

## Planning Log

See `.copilot-tracking/plans/logs/2026-04-20/in-memory-caching-controllers-log.md` for discrepancy tracking, implementation paths considered, and suggested follow-on work.

## Dependencies

* .NET 8 SDK (per `src/global.json`).
* NuGet `Microsoft.Extensions.Caching.Hybrid` 9.0.x (supported on .NET 8 target).
* Existing `Microsoft.Extensions.Caching.StackExchangeRedis` (already referenced; not used by this scope but compatibility verified).
* XUnit (already referenced by `Relecloud.Tests.csproj`).

## Success Criteria

* Every cacheable GET endpoint listed in research §"GET Endpoint Inventory" is wrapped with `IGetEndpointCache.GetOrCreateAsync` using the documented TTL and tags — Traces to: research §"GET Endpoint Inventory" and User Requirement #1.
* All write endpoints (`Create/Update/Delete` Concert, `Purchase` Tickets, `CreateOrUpdate` User) call `RemoveByTagAsync` after a successful result — Traces to: research §"Implementation Patterns" tag invalidation.
* `App:Cache:Enabled=false` produces behavior identical to today (no caching) via `NoOpGetEndpointCache` — Traces to: Derived Objective #1 (conditional Mock↔Real DI).
* `dotnet build src/Relecloud.sln` succeeds with no warnings introduced by the change — Traces to: Phase 6 validation.
* `dotnet test src/Relecloud.Tests/Relecloud.Tests.csproj` passes with new cache tests — Traces to: Phase 5.
* Existing repository-layer cache on `GetUpcomingConcertsAsync` continues to function unchanged (no double-caching introduced) — Traces to: DD-01.
