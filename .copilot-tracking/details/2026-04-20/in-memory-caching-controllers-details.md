<!-- markdownlint-disable-file -->
# Implementation Details: In-Memory Caching for Controller GET Methods

## Context Reference

Sources:

* .copilot-tracking/research/2026-04-20/in-memory-caching-controllers-research.md (primary research, full code samples).
* .copilot-tracking/research/subagents/2026-04-20/codebase-controllers-survey.md
* .copilot-tracking/research/subagents/2026-04-20/caching-libraries-comparison.md
* .copilot-tracking/research/subagents/2026-04-20/caching-best-practices.md

## Implementation Phase 1: Shared cache abstraction in Relecloud.Web.Models

<!-- parallelizable: false -->

### Step 1.1: Add HybridCache package to Models project

Add the `Microsoft.Extensions.Caching.Hybrid` PackageReference (latest 9.0.x; works on `net8.0`).

Files:
* src/Relecloud.Web.Models/Relecloud.Web.Models.csproj — add `<PackageReference Include="Microsoft.Extensions.Caching.Hybrid" Version="9.0.*" />`.

Success criteria:
* `dotnet restore src/Relecloud.Web.Models/Relecloud.Web.Models.csproj` succeeds.

Dependencies:
* None.

### Step 1.2: Create IGetEndpointCache interface

Create the abstraction exactly as documented in research §"Cache abstraction (shared by both projects)" with XML doc comments per `csharp-docs` skill.

Files:
* src/Relecloud.Web.Models/Caching/IGetEndpointCache.cs — interface with `GetOrCreateAsync<T>`, `RemoveByTagAsync`, `RemoveAsync`.

Discrepancy references:
* Addresses Derived Objective #1 (conditional Mock↔Real DI).

Success criteria:
* Interface compiles; all members documented with `<summary>`.

Context references:
* .copilot-tracking/research/2026-04-20/in-memory-caching-controllers-research.md (Lines 175-196) — interface definition.

### Step 1.3: Create HybridGetEndpointCache implementation

Real implementation that delegates to `HybridCache`. Use `internal sealed`; expose via DI registration only.

Files:
* src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs — see research lines 198-230 for the verbatim code.

Success criteria:
* Compiles against `Microsoft.Extensions.Caching.Hybrid`.

Context references:
* .copilot-tracking/research/2026-04-20/in-memory-caching-controllers-research.md (Lines 198-230).

### Step 1.4: Create NoOpGetEndpointCache implementation

Pass-through implementation used when `App:Cache:Enabled = false` (mirrors Mock services pattern).

Files:
* src/Relecloud.Web.Models/Caching/NoOpGetEndpointCache.cs — see research lines 232-248.

Success criteria:
* `GetOrCreateAsync` always invokes the factory; `RemoveByTagAsync`/`RemoveAsync` are no-ops returning `ValueTask.CompletedTask`.

### Step 1.5: Build the Models project

Validate the abstraction compiles before downstream phases.

Validation commands:
* `dotnet build src/Relecloud.Web.Models/Relecloud.Web.Models.csproj` — Models project only.

## Implementation Phase 2: API project — DI registration and cache keys

<!-- parallelizable: false -->

### Step 2.1: Add HybridCache package to API csproj

Files:
* src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj — add `<PackageReference Include="Microsoft.Extensions.Caching.Hybrid" Version="9.0.*" />`.

Success criteria:
* `dotnet restore` succeeds.

Dependencies:
* Phase 1 complete (Models exposes the abstraction).

### Step 2.2: Register caching services in API Startup

Add a private `AddGetEndpointCache(IServiceCollection services)` method following the existing private-method pattern (`AddTicketManagementService`, `AddDistributedSession`). Call it from `ConfigureServices` after `AddTicketImageService(services);`.

Files:
* src/Relecloud.Web.CallCenter.Api/Startup.cs — add private method and call site (around the existing `AddDistributedSession` block, lines 130-143).

Body of the new method:

```csharp
private void AddGetEndpointCache(IServiceCollection services)
{
    var cachingEnabled = Configuration.GetValue("App:Cache:Enabled", defaultValue: true);
    if (cachingEnabled)
    {
        services.AddMemoryCache(options => options.SizeLimit = 50_000);
        services.AddHybridCache(options =>
        {
            options.DefaultEntryOptions = new HybridCacheEntryOptions
            {
                Expiration = TimeSpan.FromMinutes(10),
                LocalCacheExpiration = TimeSpan.FromMinutes(10)
            };
        });
        services.AddSingleton<IGetEndpointCache, HybridGetEndpointCache>();
    }
    else
    {
        services.AddSingleton<IGetEndpointCache, NoOpGetEndpointCache>();
    }
}
```

Discrepancy references:
* Addresses Derived Objective #1 (conditional Mock↔Real DI).

Success criteria:
* `Startup.ConfigureServices` calls `AddGetEndpointCache(services);`.

Context references:
* src/Relecloud.Web.CallCenter.Api/Startup.cs lines 33-62 — existing `ConfigureServices` body.

### Step 2.3: Extend CacheKeys with versioned helpers and tag constants

Preserve existing constants (`UpcomingConcerts`, `ConcertIdServiceMap`); add new helpers and tag constants. Use `v1` version prefix.

Files:
* src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs — extended file:

```csharp
namespace Relecloud.Web.Api.Infrastructure;

public static class CacheKeys
{
    public const string Version = "v1";

    // Existing — keep unchanged for repository-layer cache compatibility.
    public const string UpcomingConcerts = "UpcomingConcerts";
    public const string ConcertIdServiceMap = "ConcertIdServiceMap";

    // Tags
    public const string ConcertsTag = "concerts";
    public static string ConcertTag(int id) => $"concert:{id}";
    public static string TicketsTag(string userId) => $"tickets:{userId}";
    public static string TicketTag(int id) => $"ticket:{id}";
    public static string UserTag(string id) => $"user:{id}";

    // Keys
    public static string Concert(int id) => $"rc:{Version}:concerts:{id}";
    public static string ConcertsByIds(string normalizedIds) => $"rc:{Version}:concerts:byid:{normalizedIds}";
    public static string Ticket(int id) => $"rc:{Version}:ticket:{id}";
    public static string Tickets(string userId, int skip, int take) => $"rc:{Version}:tickets:{userId}:{skip}:{take}";
    public static string User(string id) => $"rc:{Version}:user:{id}";
}
```

Discrepancy references:
* Note DR-05 (preserves existing `UpcomingConcerts` constant used by repository cache; do not remove).

Success criteria:
* All existing references to `CacheKeys.UpcomingConcerts` continue to compile.

### Step 2.4: Add App:Cache configuration

Files:
* src/Relecloud.Web.CallCenter.Api/appsettings.json — add `"App": { "Cache": { "Enabled": true, "DefaultAbsoluteExpirationMinutes": 10 } }`.
* src/Relecloud.Web.CallCenter.Api/appsettings.Development.json — same block; default to `true` so dev sees cached behavior.

Success criteria:
* JSON parses and Configuration binding works on startup.

### Step 2.5: Build API

Validation commands:
* Run VS Code task `buildapi` (`dotnet build .../Relecloud.Web.CallCenter.Api.csproj`).

## Implementation Phase 3: API controllers — wrap GETs and invalidate writes

<!-- parallelizable: false -->

### Step 3.1: Wrap ConcertController.GetAsync(int id)

Inject `IGetEndpointCache` (constructor injection — preferred over `[FromServices]` for consistency with existing controller style). Cache only the persistent fields; recompute live `NumberOfTicketsForSale` after the cache hit.

Files:
* src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs lines 31-50 — replace body of `GetAsync`:

```csharp
public async Task<ActionResult> GetAsync(int id, CancellationToken ct)
{
    try
    {
        var concert = await this.cache.GetOrCreateAsync(
            CacheKeys.Concert(id),
            async _ => await this.concertRepository.GetConcertByIdAsync(id),
            absoluteExpiration: TimeSpan.FromMinutes(5),
            tags: new[] { CacheKeys.ConcertsTag, CacheKeys.ConcertTag(id) },
            cancellationToken: ct);

        if (concert == null) return NotFound();
        concert.NumberOfTicketsForSale = await CountAvailableTicketsAsync(concert.Id);
        return Ok(concert);
    }
    catch (Exception ex)
    {
        this.logger.LogError(ex, "Unhandled exception from ConcertController.GetAsync");
        return Problem("Unable to Get the concert");
    }
}
```

Also: add `private readonly IGetEndpointCache cache;` field and update constructor.

Success criteria:
* Cache-miss path identical to current behavior; cache-hit returns same shape with fresh availability count.

### Step 3.2: Wrap GetConcertsByIdAsync (materialize IAsyncEnumerable)

Convert from `IAsyncEnumerable<Concert>` to `Task<ActionResult<IReadOnlyList<Concert>>>`. Materialize before caching. Sort/normalize the parsed id list before formatting the cache key.

Files:
* src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs lines 200-217 — change return type to `Task<ActionResult<IReadOnlyList<Concert>>>`, materialize, cache 5 min, key uses `string.Join(',', ids.OrderBy(i=>i))`.

Success criteria:
* Existing callers receive a JSON array (semantically equivalent to materialized `IAsyncEnumerable`).
* Cache key is order-independent for the same id set.

### Step 3.3: Defer GetUpcomingConcertsAsync wrapping

Do NOT wrap `GetUpcomingConcertsAsync` at the controller layer — repository already caches via `IDistributedCache` (`CacheKeys.UpcomingConcerts`, 1-hour TTL). Add a comment in the controller method linking to the follow-on item.

Files:
* src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs lines 187-198 — add comment:

```csharp
// NOTE: Caching is intentionally handled at the repository layer
// (SqlDatabaseConcertRepository.GetUpcomingConcertsAsync, 1h TTL).
// Migration to HybridCache for unified L1+L2 is tracked as WI-02.
```

Discrepancy references:
* Addresses DD-01 in Planning Log.

Success criteria:
* No code change to the action body; only a clarifying comment.

### Step 3.4: Invalidate concerts cache on writes

Files:
* src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs:
  * `CreateAsync` (lines 56-92) — after `CreatedAtRoute`, await `cache.RemoveByTagAsync(CacheKeys.ConcertsTag)`.
  * `UpdateAsync` (lines 95-145) — after `Accepted(model)`, await `cache.RemoveByTagAsync(CacheKeys.ConcertsTag)` and `cache.RemoveByTagAsync(CacheKeys.ConcertTag(model.Id))`.
  * `DeleteAsync` (lines 147-184) — after `Ok()`, await `cache.RemoveByTagAsync(CacheKeys.ConcertsTag)` and `cache.RemoveByTagAsync(CacheKeys.ConcertTag(id))`.

Important: refactor the existing return-then-side-effect pattern; capture the result first, invalidate, then return. Do not invalidate in error paths.

Success criteria:
* Tag eviction occurs only after `await this.concertRepository.{Create|Update|Delete}ConcertAsync(...)` completes successfully.

### Step 3.5: Wrap TicketController.GetAsync(int id)

Files:
* src/Relecloud.Web.CallCenter.Api/Controllers/TicketController.cs lines 32-55 — wrap with key `CacheKeys.Ticket(id)`, TTL 1 minute, tag `CacheKeys.TicketTag(id)`. Inject `IGetEndpointCache` via constructor.

Note: action is `[Authorize]`. Auth runs before action; cache key does NOT need user id because ticket id is globally unique and the same ticket data is returned regardless of which authorized caller fetches it.

Success criteria:
* Compiles; second call within 1 minute hits cache.

### Step 3.6: Wrap TicketController.GetAllTicketsAsync

Route is `GET /api/Ticket/ForUser/{userId}` (verified in code; corrects research DR-02). Materialize the `PagedResult<Concert>` before caching.

Files:
* src/Relecloud.Web.CallCenter.Api/Controllers/TicketController.cs lines 57-73 — wrap with key `CacheKeys.Tickets(userId, skip, take)`, TTL 2 minutes, tag `CacheKeys.TicketsTag(userId)`.

Success criteria:
* Subsequent paged requests within 2 minutes hit cache.

### Step 3.7: Invalidate tickets cache on Purchase

Files:
* src/Relecloud.Web.CallCenter.Api/Controllers/TicketController.cs `PurchaseTicketsAsync` — after a successful purchase result, await:
  * `cache.RemoveByTagAsync(CacheKeys.TicketsTag(userId))`
  * `cache.RemoveByTagAsync(CacheKeys.ConcertsTag)` — purchase changes availability counts.

Success criteria:
* Eviction occurs only on the success branch.

### Step 3.8: Wrap UserController.GetAsync and invalidate on update

Files:
* src/Relecloud.Web.CallCenter.Api/Controllers/UserController.cs lines 21-43 — inject `IGetEndpointCache`; wrap with key `CacheKeys.User(id)`, TTL 5 minutes, tag `CacheKeys.UserTag(id)`.
* Same file `CreateOrUpdateUserAsync` lines 45-67 — after successful `Accepted()`, await `cache.RemoveByTagAsync(CacheKeys.UserTag(model.Id))`.

Discrepancy references:
* Addresses DR-04 (UserController endpoints not in original research inventory).

Success criteria:
* Subsequent GET within 5 minutes hits cache; update triggers eviction.

### Step 3.9: Skip ImageController

Files:
* src/Relecloud.Web.CallCenter.Api/Controllers/ImageController.cs — add a single comment near class top:

```csharp
// Caching intentionally skipped: image responses are large binary streams
// with low repeat-rate per request scope. See research §"GET Endpoint Inventory".
```

Success criteria:
* No behavior change.

### Step 3.10: Wrap SearchController.SuggestConcertsAsync

Files:
* src/Relecloud.Web.CallCenter.Api/Controllers/SearchController.cs lines 40-54 — inject `IGetEndpointCache`; wrap `SuggestAsync(query)` with key `CacheKeys.Suggest(query.Trim().ToLowerInvariant())`, TTL 5 minutes, tag `CacheKeys.ConcertsTag`. When `query` is null or whitespace, skip the cache and call the service directly (returns empty list naturally).

Also add `Suggest(string normQ) => $"rc:{Version}:concerts:suggest:{normQ}"` helper to `CacheKeys.cs` (Step 2.3).

Note: `SearchController.SearchConcertsAsync` is `[HttpPost]` — out of scope per research, no caching applied.

Discrepancy references:
* Addresses DR-07 in Planning Log.

Success criteria:
* Repeated suggestion query within 5 minutes hits cache; empty/whitespace query bypasses cache and returns `Ok(empty)`.

Context references:
* src/Relecloud.Web.CallCenter.Api/Controllers/SearchController.cs lines 40-54.

### Step 3.11: Build API

Validation commands:
* Run VS Code task `buildapi`.

## Implementation Phase 4: Frontend project — DI, OutputCache policies, and GET wrapping

<!-- parallelizable: false -->

### Step 4.1: Add HybridCache package to frontend csproj

Files:
* src/Relecloud.Web.CallCenter/Relecloud.Web.CallCenter.csproj — add `<PackageReference Include="Microsoft.Extensions.Caching.Hybrid" Version="9.0.*" />`.

Note: target is `net8.0-windows`; HybridCache 9.0.x supports `net8.0` and is compatible.

Success criteria:
* `dotnet restore` succeeds.

### Step 4.2: Register caching and OutputCache in frontend Startup

Files:
* src/Relecloud.Web.CallCenter/Startup.cs — add two private methods:

```csharp
private void AddGetEndpointCache(IServiceCollection services)
{
    var cachingEnabled = Configuration.GetValue("App:Cache:Enabled", defaultValue: true);
    if (cachingEnabled)
    {
        services.AddMemoryCache(options => options.SizeLimit = 50_000);
        services.AddHybridCache(options =>
        {
            options.DefaultEntryOptions = new HybridCacheEntryOptions
            {
                Expiration = TimeSpan.FromMinutes(10),
                LocalCacheExpiration = TimeSpan.FromMinutes(10)
            };
        });
        services.AddSingleton<IGetEndpointCache, HybridGetEndpointCache>();
    }
    else
    {
        services.AddSingleton<IGetEndpointCache, NoOpGetEndpointCache>();
    }
}

private void AddOutputCacheServices(IServiceCollection services)
{
    services.AddOutputCache(options =>
    {
        options.AddBasePolicy(b => b.NoCache()); // safe default
        options.AddPolicy("ConcertList", b => b
            .Expire(TimeSpan.FromMinutes(10))
            .Tag("concerts"));
        options.AddPolicy("ConcertDetails", b => b
            .Expire(TimeSpan.FromMinutes(5))
            .SetVaryByRouteValue("id")
            .Tag("concerts"));
        options.AddPolicy("Search", b => b
            .Expire(TimeSpan.FromMinutes(2))
            .SetVaryByQuery("Query", "Page", "PageSize")
            .Tag("concerts"));
    });
}
```

Call both from `ConfigureServices` after `services.AddSession();`. In `Configure`, add `app.UseOutputCache();` after `app.UseRouting()` (or equivalent) and before endpoint mapping.

Success criteria:
* Frontend builds; OutputCache middleware is in the pipeline.

Context references:
* src/Relecloud.Web.CallCenter/Startup.cs lines 38-60 — existing `ConfigureServices`.

### Step 4.3: Add App:Cache config to frontend

Files:
* src/Relecloud.Web.CallCenter/appsettings.json
* src/Relecloud.Web.CallCenter/appsettings.Development.json — both with `"App": { "Cache": { "Enabled": true, "DefaultAbsoluteExpirationMinutes": 10 } }`.

Success criteria:
* JSON valid.

### Step 4.4: Frontend-local CacheKeys helper

Frontend does not reference `Relecloud.Web.CallCenter.Api`. Add a small helper that mirrors the API helpers it needs.

Files:
* src/Relecloud.Web.CallCenter/Infrastructure/CacheKeys.cs — namespace `Relecloud.Web.CallCenter.Infrastructure`, mirror constants (`Version="v1"`, `ConcertsTag`, `ConcertTag`, `TicketsTag`, helpers `Concert(int)`, `ConcertList(int)`, `Search(string)`, `Suggest(string)`, `Tickets(userId, page)`).

Success criteria:
* Compiles; no name clash with `Relecloud.Web.CallCenter.Infrastructure.CacheKeys` if one already exists (verified: file does not exist).

### Step 4.5: Wrap ConcertController.Index and add OutputCache

Files:
* src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs lines 32-46 — inject `IGetEndpointCache`; wrap `GetUpcomingConcertsAsync(10)` call with `cache.GetOrCreateAsync(CacheKeys.ConcertList(10), ..., 10 min, [ConcertsTag])`. Apply `[OutputCache(PolicyName = "ConcertList")]` to the action.

Success criteria:
* Two layers (OutputCache short-circuits before action; `IGetEndpointCache` covers any vary-by miss).

### Step 4.6: Wrap ConcertController.Details and add OutputCache

Files:
* src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs lines 191-213 — inject the cache, wrap `GetConcertByIdAsync(id)` with `CacheKeys.Concert(id)`, 5 min, tags `[ConcertsTag, ConcertTag(id)]`. Apply `[OutputCache(PolicyName = "ConcertDetails")]`.

Important: only return the cached concert if visible OR caller is admin — keep the existing visibility check AFTER the cache fetch so admins still see hidden concerts.

Success criteria:
* Hidden concerts redirect to Index for non-admin even on cache hit.

### Step 4.7: Wrap ConcertController.Search

Files:
* src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs lines 217-237 — wrap `SearchAsync(request)` with key `CacheKeys.Search(normalize(request))` where normalize returns `q={lower-trim}|p={page}|s={pageSize}`. TTL 2 minutes, tag `ConcertsTag`. Skip caching when `request.Query` is null/empty (early return path unchanged).

Success criteria:
* Same query within 2 minutes hits cache.

### Step 4.8: Wrap ConcertController.Suggest

Files:
* src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs lines 240-256 — wrap `SuggestAsync(query)` with key `CacheKeys.Suggest(query.Trim().ToLowerInvariant())`, TTL 5 minutes, tag `ConcertsTag`. Skip when `query` is null/empty.

Success criteria:
* Repeat query within 5 minutes hits cache.

### Step 4.9: Skip admin form GETs

Files:
* src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs — add a comment above `Create() [HttpGet]`, `Edit(int id) [HttpGet]`, `Delete(int id) [HttpGet]` actions: `// Skipped: admin form load must always reflect current state.`

Success criteria:
* No behavior change.

### Step 4.10: Invalidate frontend caches on writes

Inject both `IGetEndpointCache` and `IOutputCacheStore`. After successful `Create([HttpPost])`, `Edit([HttpPost])`, `DeleteConfirmed`, await:

* `cache.RemoveByTagAsync(CacheKeys.ConcertsTag)`
* `cache.RemoveByTagAsync(CacheKeys.ConcertTag(id))` for edit/delete
* `outputCacheStore.EvictByTagAsync("concerts", default)`

Files:
* src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs `Create` (POST) lines 60-90, `Edit` (POST) lines 117-141, `DeleteConfirmed` lines 167-186.

Success criteria:
* Eviction happens only on success branches; both HybridCache tags and OutputCache tags invalidated.

### Step 4.11: Wrap TicketController.Index

Files:
* src/Relecloud.Web.CallCenter/Controllers/TicketController.cs lines 30-50 — inject `IGetEndpointCache`; wrap `GetAllTicketsAsync(userId, currentPage * pageSize, pageSize)` with key `CacheKeys.Tickets(userId, currentPage)`, TTL 2 minutes, tag `TicketsTag(userId)`. Materialize result before caching (already materialized — `PagedResult<Ticket>`).

Important: do NOT apply `[OutputCache]` here — request is authenticated and OutputCache base policy is `NoCache`.

Success criteria:
* Per-user, per-page cache; no cross-user contamination.

### Step 4.12: HomeController + skipped controllers

Files:
* src/Relecloud.Web.CallCenter/Controllers/HomeController.cs:
  * `Index` (line 14) — apply `[OutputCache(PolicyName = "Home")]`; the page is anonymous and static so OutputCache is sufficient (no need for `IGetEndpointCache`).
  * `Error` (line 19) — add comment `// Skipped: error responses must reflect current request state.`
* src/Relecloud.Web.CallCenter/Controllers/CartController.cs — add comment `// Skipped: session/cookie-scoped state.`
* src/Relecloud.Web.CallCenter/Controllers/ImageController.cs — add comment `// Skipped: binary content.`

Also: add a `"Home"` policy to `AddOutputCacheServices(...)` in Step 4.2:

```csharp
options.AddPolicy("Home", b => b.Expire(TimeSpan.FromMinutes(10)).Tag("home"));
```

Discrepancy references:
* Addresses DR-08 in Planning Log.

Success criteria:
* `HomeController.Index` is short-circuited by OutputCache for 10 minutes; `Error` always renders fresh.

### Step 4.13: Build frontend

Validation commands:
* Run VS Code task `buildweb`.

## Implementation Phase 5: Telemetry and tests

<!-- parallelizable: false -->

Reason: Step 5.1 modifies `HybridGetEndpointCache` (created in Phase 1) and Step 5.3 depends on Phase 3 controllers.

### Step 5.1: Cache hit/miss telemetry

Add a static `CacheTelemetry` class exposing a `Meter` and `Counter<long>` instruments. Wrap the factory inside `HybridGetEndpointCache.GetOrCreateAsync` so a hit is detected when the factory delegate is NOT invoked.

Files:
* src/Relecloud.Web.Models/Caching/CacheTelemetry.cs — new static class:

```csharp
using System.Diagnostics.Metrics;

namespace Relecloud.Web.Models.Caching;

internal static class CacheTelemetry
{
    public const string MeterName = "Relecloud.Cache";
    public static readonly Meter Meter = new(MeterName, "1.0.0");
    public static readonly Counter<long> Hits   = Meter.CreateCounter<long>("cache.hit");
    public static readonly Counter<long> Misses = Meter.CreateCounter<long>("cache.miss");
}
```

Files:
* src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs — wrap factory:

```csharp
public ValueTask<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, ValueTask<T>> factory, ...)
{
    var invoked = false;
    Func<CancellationToken, ValueTask<T>> wrapped = ct => { invoked = true; return factory(ct); };
    var task = _cache.GetOrCreateAsync(key, wrapped, options, tags, cancellationToken);
    // After completion, increment counter
    return Track(task, key, () => invoked);
}
```

Provide a small async helper `Track` that awaits and increments `Hits` or `Misses` keyed by `cache.key.prefix` (first three colon segments) tag.

Success criteria:
* Counters increment correctly during integration test (Step 5.3).

Dependencies:
* Phase 1 (HybridGetEndpointCache exists).

### Step 5.2: Unit tests for keys and no-op cache

Files:
* src/Relecloud.Tests/Caching/CacheKeysTests.cs — XUnit `[Theory]` over `(int id, string expected)` for `Concert`, `Tickets`, `User`; assert tag constants are stable strings.
* src/Relecloud.Tests/Caching/NoOpGetEndpointCacheTests.cs — assert factory invoked every call; assert `RemoveByTagAsync`/`RemoveAsync` complete without exception.

Note: `src/Relecloud.Tests/Relecloud.Tests.csproj` is currently empty — add references to xUnit, `Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`, and ProjectReferences to `Relecloud.Web.Models` and `Relecloud.Web.CallCenter.Api` (for shared CacheKeys).

Success criteria:
* `dotnet test` runs and tests pass.

### Step 5.3: Integration test for cache hit on ConcertController.GetAsync

Files:
* src/Relecloud.Tests/Controllers/ConcertControllerCacheTests.cs — use `WebApplicationFactory<Program>` or instantiate the controller directly with a counting `IConcertRepository` mock. Assert that two calls to `GetAsync(42)` invoke the repository exactly once when `IGetEndpointCache = HybridGetEndpointCache`.

Success criteria:
* Test green; counter on the mock = 1.

## Implementation Phase 6: Full validation

<!-- parallelizable: false -->

### Step 6.1: Solution build

Validation commands:
* `dotnet build src/Relecloud.sln /property:GenerateFullPaths=true /consoleloggerparameters:NoSummary`

### Step 6.2: Run tests

Validation commands:
* `dotnet test src/Relecloud.Tests/Relecloud.Tests.csproj`

### Step 6.3: Manual smoke with caching disabled

Set `App:Cache:Enabled=false` in `appsettings.Development.json`, run `buildapi`/`buildweb`, hit a few endpoints, verify behavior matches today's baseline (no cache headers, fresh data each call).

### Step 6.4: Report blocking issues

If validation surfaces issues beyond minor compile fixes, document them in the changes file and recommend follow-on planning rather than inline rework.

## Dependencies

* .NET 8 SDK (per `src/global.json`).
* NuGet `Microsoft.Extensions.Caching.Hybrid` 9.0.x.

## Success Criteria

* All cacheable GET actions wrapped with `IGetEndpointCache.GetOrCreateAsync`.
* All write actions invalidate by tag.
* Toggle `App:Cache:Enabled=false` returns to baseline behavior.
* `dotnet build` and `dotnet test` succeed.
