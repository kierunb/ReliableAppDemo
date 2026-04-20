<!-- markdownlint-disable-file -->
# Release Changes: In-Memory Caching for Controller GET Methods

**Related Plan**: in-memory-caching-controllers-plan.instructions.md
**Implementation Date**: 2026-04-20

## Summary

Add in-memory caching to every cacheable GET action across `Relecloud.Web.CallCenter` (MVC frontend) and `Relecloud.Web.CallCenter.Api` (REST API) using a shared `IGetEndpointCache` abstraction backed by `Microsoft.Extensions.Caching.Hybrid` (L1 only), complemented by `[OutputCache]` policies for anonymous public frontend GETs.

## Changes

### Added

* src/Relecloud.Web.Models/Caching/IGetEndpointCache.cs - public cache abstraction with XML doc comments
* src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs - real implementation delegating to `HybridCache`
* src/Relecloud.Web.Models/Caching/NoOpGetEndpointCache.cs - pass-through implementation for disabled cache
* src/Relecloud.Web.Models/Caching/CacheTelemetry.cs - `Meter Relecloud.Cache` with `cache.hit`/`cache.miss`/`cache.eviction` counters
* src/Relecloud.Tests/Caching/CacheKeysTests.cs - XUnit tests for key/tag helpers
* src/Relecloud.Tests/Caching/NoOpGetEndpointCacheTests.cs - XUnit tests for no-op cache pass-through
* src/Relecloud.Tests/Controllers/ConcertControllerCacheTests.cs - integration test proving cache hit on second `GetAsync` call

### Modified

* src/Relecloud.Web.Models/Relecloud.Web.Models.csproj - added `Microsoft.Extensions.Caching.Hybrid` 9.0.* PackageReference
* src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj - added `Microsoft.Extensions.Caching.Hybrid` 9.0.* PackageReference
* src/Relecloud.Web.CallCenter.Api/Startup.cs - added private `AddGetEndpointCache` registering `HybridCache`/`IGetEndpointCache` toggled by `App:Cache:Enabled`
* src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs - extended with versioned key/tag helpers (preserved existing constants)
* src/Relecloud.Web.CallCenter.Api/appsettings.json - added `App:Cache` configuration block
* src/Relecloud.Web.CallCenter.Api/appsettings.Development.json - added `App:Cache` configuration block
* src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs - promoted from `internal sealed` to `public sealed` (required for cross-assembly DI)
* src/Relecloud.Web.Models/Caching/NoOpGetEndpointCache.cs - promoted from `internal sealed` to `public sealed` (required for cross-assembly DI)
* src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs - wrapped GET actions in cache, materialized `GetConcertsByIdAsync`, added tag invalidation on Create/Update/Delete
* src/Relecloud.Web.CallCenter.Api/Controllers/TicketController.cs - wrapped GET actions, invalidate tickets/concerts tags after purchase
* src/Relecloud.Web.CallCenter.Api/Controllers/UserController.cs - wrapped GET, invalidate user tag after CreateOrUpdate
* src/Relecloud.Web.CallCenter.Api/Controllers/SearchController.cs - wrapped SuggestConcertsAsync with cache bypass for empty query
* src/Relecloud.Web.CallCenter.Api/Controllers/ImageController.cs - added skip-caching documentation comment
* src/Relecloud.Web.CallCenter/Relecloud.Web.CallCenter.csproj - added `Microsoft.Extensions.Caching.Hybrid` 9.0.* PackageReference
* src/Relecloud.Web.CallCenter/Startup.cs - added `AddGetEndpointCache`, `AddOutputCacheServices`, and `app.UseOutputCache()` middleware
* src/Relecloud.Web.CallCenter/appsettings.json - added `App:Cache` block
* src/Relecloud.Web.CallCenter/appsettings.Development.json - added `App:Cache` block
* src/Relecloud.Web.CallCenter/Infrastructure/CacheKeys.cs - extended with versioned helpers/tags (preserved `UpcomingConcerts`)
* src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs - wrapped Index/Details/Search/Suggest, added OutputCache attributes, invalidate on writes
* src/Relecloud.Web.CallCenter/Controllers/TicketController.cs - wrapped Index per-user/per-page
* src/Relecloud.Web.CallCenter/Controllers/HomeController.cs - applied `[OutputCache(PolicyName = "Home")]` on Index; skip comment on Error
* src/Relecloud.Web.CallCenter/Controllers/CartController.cs - skip-caching documentation comment
* src/Relecloud.Web.CallCenter/Controllers/ImageController.cs - skip-caching documentation comment
* src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs - instrumented `GetOrCreateAsync` and removal methods with hit/miss/eviction counters and bounded-cardinality `cache.key.prefix` tag
* src/Relecloud.Tests/Relecloud.Tests.csproj - retargeted to `net8.0-windows`, added project references to Models/API and `Microsoft.Extensions.Caching.Hybrid` package

### Removed

## Additional or Deviating Changes

* `HybridGetEndpointCache` and `NoOpGetEndpointCache` were promoted from `internal sealed` to `public sealed`.
  * Reason: details specify `internal sealed` but the API/Frontend projects register them in DI from another assembly, so they must be `public`. The interface `IGetEndpointCache` is already public.
* `ConcertController.GetConcertsByIdAsync` return type changed from `IAsyncEnumerable<Concert>` to `Task<ActionResult<IReadOnlyList<Concert>>>`.
  * Reason: required to materialize results before caching; semantically equivalent JSON array on the wire.
* Frontend `CacheKeys.cs` already existed with `UpcomingConcerts`; extended in place rather than overwriting.
  * Reason: preserve existing repository-layer cache constant.
* Frontend `Search` action wraps inner cache only; `[OutputCache(PolicyName = "Search")]` policy is registered but not yet attached.
  * Reason: detail Step 4.7 specified inner cache only; attaching the policy would require explicit early-return for empty queries to avoid caching them.
* No `AccountController` exists in the frontend project, so the skip comment requirement in Step 4.12 was satisfied for the existing controllers only.
* `src/Relecloud.Tests/Relecloud.Tests.csproj` TFM was changed from `net8.0` to `net8.0-windows`.
  * Reason: required to add a project reference to `Relecloud.Web.CallCenter.Api`, which targets `net8.0-windows`.

## Release Summary

**Phases completed:** 6 / 6.

**Files affected:**

* Added (7): `src/Relecloud.Web.Models/Caching/IGetEndpointCache.cs`, `HybridGetEndpointCache.cs`, `NoOpGetEndpointCache.cs`, `CacheTelemetry.cs`; `src/Relecloud.Tests/Caching/CacheKeysTests.cs`, `NoOpGetEndpointCacheTests.cs`; `src/Relecloud.Tests/Controllers/ConcertControllerCacheTests.cs`.
* Modified (16): `Relecloud.Web.Models.csproj`, `Relecloud.Web.CallCenter.Api.csproj`, `Relecloud.Web.CallCenter.csproj`, `Relecloud.Tests.csproj`; API `Startup.cs`, `Infrastructure/CacheKeys.cs`, both API appsettings files; API controllers `ConcertController.cs`, `TicketController.cs`, `UserController.cs`, `SearchController.cs`, `ImageController.cs`; Frontend `Startup.cs`, `Infrastructure/CacheKeys.cs`, both frontend appsettings files; Frontend controllers `ConcertController.cs`, `TicketController.cs`, `HomeController.cs`, `CartController.cs`, `ImageController.cs`.
* Removed: none.

**Dependency / infrastructure changes:**

* Added `Microsoft.Extensions.Caching.Hybrid` 9.0.* PackageReference to `Relecloud.Web.Models`, `Relecloud.Web.CallCenter.Api`, `Relecloud.Web.CallCenter`, and `Relecloud.Tests`.
* `Relecloud.Tests` retargeted from `net8.0` to `net8.0-windows` to allow project reference to the API project.
* New configuration key `App:Cache:Enabled` (default `true`) added to all four appsettings files; toggle to `false` activates `NoOpGetEndpointCache`.

**Validation:**

* `dotnet build src/Relecloud.sln` — success, 0 errors (1 pre-existing unrelated `ASPDEPR007` warning).
* `dotnet test src/Relecloud.Tests/Relecloud.Tests.csproj` — 16 / 16 passed, 0 failed.

**Deployment notes:** No infra changes. Cache is L1-only (in-memory per instance); each App Service instance maintains its own cache. Tag-based invalidation propagates only within a single instance, so brief inconsistency windows are possible across replicas — acceptable for the chosen TTLs (1–10 minutes). Set `App:Cache:Enabled=false` to disable caching globally without redeploy.
