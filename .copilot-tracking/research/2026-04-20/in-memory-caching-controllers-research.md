<!-- markdownlint-disable-file -->
# Task Research: In-Memory Caching for Controller GET Methods

Research and recommend a single, popular, production-ready in-memory caching approach for every GET endpoint across the two Relecloud Reliable Web App projects (`Relecloud.Web.CallCenter` MVC frontend and `Relecloud.Web.CallCenter.Api` REST API), comparing the popular options used in the .NET 8 ecosystem.

## Task Implementation Requests

* Add in-memory caching to every GET method in every controller across both web projects.
* Compare the popular ASP.NET Core in-memory caching options (built-in and community).
* Recommend ONE approach with rationale, code samples, key/eviction strategy, and invalidation patterns aligned with the project's conditional-mock-vs-real DI pattern and the existing repository-layer cache-aside precedent.

## Scope and Success Criteria

* **Scope:** GET-style HTTP endpoints in `src/Relecloud.Web.CallCenter/Controllers` (MVC) and `src/Relecloud.Web.CallCenter.Api/Controllers` (Web API). In-process / in-memory cache only. Distributed cache (Azure Managed Redis) is **out of scope** for the implementation but called out as the future L2 path because IaC already provisions Redis (`infra/modules/application-resources.bicep:376-395`).
* **Assumptions:**
  * .NET 8 (per `src/global.json`); ASP.NET Core 8 features available.
  * App Service can run multiple instances → in-memory cache is per-instance and only acceptable for *eventually-consistent, non-user-specific* reads.
  * Existing Polly retry + circuit-breaker policies on the frontend → API HttpClient remain in place; caching reduces pressure on those policies.
  * Existing repository-layer cache-aside (`SqlDatabaseConcertRepository.GetUpcomingConcertsAsync` using `IDistributedCache` + `CacheKeys.UpcomingConcerts`, 1 h TTL, invalidated on Create/Update/Delete) is the pattern to mirror.
* **Success Criteria:**
  * Inventory of every controller GET endpoint with cache decision (cache / do-not-cache / cache-with-user-key).
  * Comparison of `IMemoryCache`, Response Caching, Output Caching, `HybridCache`, `LazyCache`, `FusionCache`, `EasyCaching` (and a historical note on `CacheManager`).
  * One selected approach with paste-ready samples for both controller styles and the conditional-DI registration pattern.
  * Explicit invalidation map: which write endpoints evict which cache keys/tags.

## Outline

1. Inventory of GET endpoints and current caching state (from codebase survey subagent).
2. Comparison matrix of popular in-memory caching libraries (from libraries subagent).
3. Best-practice patterns: keying, eviction, stampede, invalidation, observability (from best-practices subagent).
4. **Selected approach: HybridCache (in-memory L1 only, in-controller via a small `IGetEndpointCache` abstraction) + `[OutputCache]` for anonymous public endpoints.**
5. Implementation snippets (DI, controller examples, write-side invalidation, mock pattern).
6. Considered alternatives with reasons for rejection.

## Potential Next Research

* Benchmark cache-hit-ratio targets for catalog endpoints against the current SQL baseline.
  * Reasoning: validates TTL choices and quantifies value before promoting to L2 Redis.
  * Reference: .copilot-tracking/research/subagents/2026-04-20/caching-best-practices.md §11.
* Concrete `HybridCache` migration plan for `SqlDatabaseConcertRepository` (replace current `IDistributedCache` usage with HybridCache so L1+L2 share one API).
  * Reasoning: removes duplicate caching layers when Redis is enabled.
  * Reference: .copilot-tracking/research/subagents/2026-04-20/codebase-controllers-survey.md discovery #2.
* Front Door `Cache-Control` interaction when Output Caching is enabled (avoid double caching / stale at the edge).
  * Reasoning: production sits behind Azure Front Door (infra/modules/shared-frontdoor.bicep).
  * Reference: .copilot-tracking/research/subagents/2026-04-20/caching-libraries-comparison.md Output Caching section.
* OpenTelemetry meter wiring for `Microsoft.Extensions.Caching.Hybrid` with the App Insights exporter.
  * Reasoning: needed to observe hit/miss ratio in production.

## Research Executed

### File Analysis (consolidated from subagent codebase survey)

* src/Relecloud.Web.CallCenter/Startup.cs:62-74 and src/Relecloud.Web.CallCenter.Api/Startup.cs:130-143
  * Only `IDistributedCache` is registered (Redis when configured, in-memory fallback otherwise). **No `AddMemoryCache`, `AddResponseCaching`, `AddOutputCache`, or `AddHybridCache` is wired anywhere.**
* src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs:24-89
  * Existing cache-aside precedent: `IDistributedCache` + JSON serialization + 1 h absolute TTL on `GetUpcomingConcertsAsync`, invalidated in Create/Update/Delete.
* src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs:1-8
  * Centralized cache-key constants (only `UpcomingConcerts` today). Convention to extend.
* src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs:31-50
  * `GetAsync` post-processes `Concert.NumberOfTicketsForSale` from a live count → naïve full-DTO caching would serve stale availability. Cache the static fields only or use a short TTL and re-read availability after the cache hit.
* src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs:187-217
  * `GetUpcomingConcertsAsync` & `GetConcertsByIdAsync` return `IAsyncEnumerable<Concert>` → must be materialized (`.ToListAsync()`) before caching.
* src/Relecloud.Web.CallCenter.Api/Controllers/SearchController.cs:24-37
  * `SearchConcertsAsync` is `[HttpPost]`, not GET → out of strict scope.
* src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs:223-240
  * Frontend `Search` IS a `[HttpGet]` → in scope.
* src/Relecloud.Web.CallCenter/Controllers/TicketController.cs:32-49 and src/Relecloud.Web.CallCenter.Api/Controllers/TicketController.cs:60-73
  * User-specific GETs keyed by `User.GetUniqueId()` / `userId`.
* src/Relecloud.Web.CallCenter/Startup.cs:136-151
  * Polly retry + circuit breaker on frontend → API HttpClient. Caching at the frontend reduces 404/5xx pressure on the breaker.
* src/Relecloud.Tests/
  * Project is empty (only `.csproj`); caching tests are greenfield.
* infra/modules/application-resources.bicep:376-395
  * Azure Managed Redis IS provisioned → clean future L1+L2 path with `HybridCache`.

### Code Search Results

* `IMemoryCache`, `MemoryCacheEntryOptions`, `[ResponseCache]`, `[OutputCache]`, `AddMemoryCache`, `AddOutputCache`, `AddHybridCache`
  * Zero matches in `src/`. Only `IDistributedCache` is currently used.
* `CacheKeys.` references
  * SqlDatabaseConcertRepository.cs:24-89 only.
* `[HttpGet]` matches
  * 14 GET actions across both projects (full inventory in §"GET Endpoint Inventory" below).

### External Research

* Microsoft Learn — Cache-aside pattern: <https://learn.microsoft.com/azure/architecture/patterns/cache-aside>
* Microsoft Learn — ASP.NET Core caching overview: <https://learn.microsoft.com/aspnet/core/performance/caching/overview>
* Microsoft Learn — `IMemoryCache`: <https://learn.microsoft.com/aspnet/core/performance/caching/memory>
* Microsoft Learn — Output caching: <https://learn.microsoft.com/aspnet/core/performance/caching/output>
* Microsoft Learn — Response caching middleware: <https://learn.microsoft.com/aspnet/core/performance/caching/middleware>
* Microsoft Learn — `HybridCache` library: <https://learn.microsoft.com/aspnet/core/performance/caching/hybrid>
* Microsoft Learn — Reliable Web App pattern (.NET) — caching guidance: <https://learn.microsoft.com/azure/architecture/web-apps/guides/reliable-web-app/dotnet/plan-implementation>
* FusionCache: <https://github.com/ZiggyCreatures/FusionCache>
* LazyCache: <https://github.com/alastairtree/LazyCache>
* EasyCaching: <https://github.com/dotnetcore/EasyCaching>
* Subagent docs:
  * .copilot-tracking/research/subagents/2026-04-20/codebase-controllers-survey.md
  * .copilot-tracking/research/subagents/2026-04-20/caching-libraries-comparison.md
  * .copilot-tracking/research/subagents/2026-04-20/caching-best-practices.md

### Project Conventions

* Conditional Mock↔Azure DI pattern (frontend Startup): if connection string/URI is configured use real implementation, else register a mock. The new caching abstraction follows the same pattern.
* Result wrapper pattern (`CreateResult`, `UpdateResult`, `DeleteResult`) — write methods continue returning these; cache invalidation happens immediately after a successful result.
* Hierarchical config keys: `App:Cache:Enabled`, `App:Cache:DefaultAbsoluteExpirationMinutes`.
* XML doc comments on public types (per `csharp-docs` skill).

## Key Discoveries

### Project Structure

The two web projects share `Relecloud.Web.Models`. Caching must be added in **both** projects:

* **API project** — caches database/search reads; aligns with the existing repository-layer precedent.
* **Frontend project** — caches API responses; reduces HttpClient load and circuit-breaker pressure.

A small shared abstraction (`IGetEndpointCache`) lets both projects use the same registration code and the same No-op implementation for tests/local-dev parity.

### GET Endpoint Inventory

| Project | Controller : Action | Route | User-specific? | Cache decision |
|---|---|---|---|---|
| API | `ConcertController.GetAllConcerts` | `GET /api/Concert` | No | Cache 60 min, tag `concerts` |
| API | `ConcertController.GetUpcomingConcertsAsync` | `GET /api/Concert/upcoming` | No | Cache 60 min, tag `concerts` (mirrors existing precedent) |
| API | `ConcertController.GetAsync(int id)` | `GET /api/Concert/{id}` | No (availability live) | Cache static fields 5 min, tag `concerts`, `concert:{id}` |
| API | `ConcertController.GetConcertsByIdAsync` | `GET /api/Concert/byid?id=...` | No | Cache 5 min, tag `concerts` |
| API | `TicketController.GetAllTicketsAsync(string userId)` | `GET /api/Ticket/{userId}` | **Yes** | Cache 2 min, key includes `userId`, tag `tickets:{userId}` |
| API | `TicketImageController.GetAsync(int ticketId)` | `GET /api/TicketImage/{ticketId}` | Yes (binary) | Skip — large bytes, low repeat-rate |
| Frontend | `ConcertController.Index` | `GET /Concert` | No | Cache 60 min, tag `concerts` |
| Frontend | `ConcertController.Details(int id)` | `GET /Concert/Details/{id}` | No (availability live) | Cache 5 min, tag `concert:{id}` |
| Frontend | `ConcertController.Search(string q, …)` | `GET /Concert/Search` | No | Cache 2 min, tag `concerts`, key includes normalized query |
| Frontend | `ConcertController.Suggest(string q)` | `GET /Concert/Suggest` | No | Cache 5 min, tag `concerts`, key includes normalized query |
| Frontend | `ConcertController.Edit(int id)` (admin) | `GET /Concert/Edit/{id}` | Admin form | Skip (admin form) |
| Frontend | `TicketController.Index` | `GET /Ticket` | **Yes** | Cache 2 min, key includes `User.GetUniqueId()`, tag `tickets:{userId}` |
| Frontend | `CartController.Index` | `GET /Cart` | **Yes (session)** | **Do not cache** (session/cookie state) |
| Frontend | `AccountController.SignIn/SignOut` | `GET /Account/...` | Auth flow | **Do not cache** |

### Implementation Patterns

* **Cache-aside** (read-through) inside the action method: try cache → fall through to underlying call → set cache.
* **Versioned key prefix** `rc:v1:...` so a rolling deploy that changes the cached shape cannot serve stale-shaped objects.
* **Tag invalidation** on writes via `HybridCache.RemoveByTagAsync("concerts")` after a successful Create/Update/Delete.
* **No caching for user-specific or session/cookie state** unless the key explicitly includes the user id; never under a shared key.
* **Materialize `IAsyncEnumerable`** before caching.
* **Conditional DI**: real `HybridCache` when `App:Cache:Enabled = true` (default), `NoOpEndpointCache` otherwise — preserving the Mock-vs-Real pattern.

### Caching Library Comparison Matrix

| Option | Type | Stampede protection | Tag invalidation | L2 (distributed) | Telemetry | Programming model | Maintenance | Verdict-fit |
|---|---|---|---|---|---|---|---|---|
| `IMemoryCache` | Built-in low-level | None (manual `SemaphoreSlim`) | None (manual `CancellationChangeToken`) | No (separate `IDistributedCache`) | Counters in .NET 9+; manual in .NET 8 | `Get/Set/GetOrCreate` | Microsoft, stable | OK but you reinvent stampede + tags |
| `[ResponseCache]` + Response Caching middleware | HTTP cache headers | N/A (client/proxy) | N/A | N/A | None | Attribute on action | Microsoft, stable | Wrong layer — relies on clients/proxies; auth requests bypass |
| `[OutputCache]` + Output Caching middleware (.NET 8) | Server-side full-response cache | **Built-in (single-flight)** | **Tag eviction supported** | In-memory by default; pluggable | Standard middleware logging | Attribute + policies | Microsoft, GA | **Excellent for anonymous public GETs**; bypasses cookies/auth automatically |
| `HybridCache` (`Microsoft.Extensions.Caching.Hybrid`) | L1 in-memory (+optional L2) | **Built-in (per-key single-flight)** | **Built-in tag eviction** | Optional via `IDistributedCache` | OpenTelemetry meter | `GetOrCreateAsync(key, factory, opts, tags)` | Microsoft, GA in .NET 9 (supported on .NET 8 via NuGet) | **Best general-purpose pick** — replaces `IMemoryCache` + `IDistributedCache` patterns |
| `LazyCache` | Wrapper around `IMemoryCache` | Lock-based single-flight | None | No | Basic | `GetOrAddAsync` | Last release 2021; author now points to HybridCache | Superseded by `HybridCache` |
| `FusionCache` | Multi-level cache framework | Built-in | Tags + backplane | Yes + backplane | OpenTelemetry first-class | `GetOrSetAsync` with rich options (fail-safe, eager refresh, soft/hard timeouts) | Active (v2.x, 2026) | Most powerful; small extra dependency vs Microsoft-shipped |
| `EasyCaching` | Provider abstraction + interception | Lock-based | Limited | Yes (Redis, Memcached) | Basic | Provider-agnostic + AOP decorators | Slower release cadence | Reasonable but less idiomatic than `HybridCache` for new code |
| `CacheManager` | Multi-tier framework | Limited | Limited | Yes | Basic | `Get/Add/Update` | Recently revived (3.0 in 2026) — note: prior research treated as unmaintained, that is no longer accurate | Niche today; ecosystem has moved on |

### Complete Examples

#### Cache abstraction (shared by both projects)

```csharp
// src/Relecloud.Web.Models/Caching/IGetEndpointCache.cs
namespace Relecloud.Web.Models.Caching;

/// <summary>
/// Thin abstraction over HybridCache that the controllers depend on, so that
/// local/test runs without caching can use a no-op implementation while
/// production uses the real HybridCache + IMemoryCache pair (and later, Redis L2).
/// </summary>
public interface IGetEndpointCache
{
    ValueTask<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, ValueTask<T>> factory,
        TimeSpan absoluteExpiration,
        IReadOnlyCollection<string>? tags = null,
        CancellationToken cancellationToken = default);

    ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default);
    ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default);
}
```

#### HybridCache-backed implementation

```csharp
// src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs
using Microsoft.Extensions.Caching.Hybrid;

namespace Relecloud.Web.Models.Caching;

internal sealed class HybridGetEndpointCache : IGetEndpointCache
{
    private readonly HybridCache _cache;

    public HybridGetEndpointCache(HybridCache cache) => _cache = cache;

    public ValueTask<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, ValueTask<T>> factory,
        TimeSpan absoluteExpiration,
        IReadOnlyCollection<string>? tags = null,
        CancellationToken cancellationToken = default)
        => _cache.GetOrCreateAsync(
            key,
            factory,
            new HybridCacheEntryOptions
            {
                Expiration = absoluteExpiration,
                LocalCacheExpiration = absoluteExpiration
            },
            tags,
            cancellationToken);

    public ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
        => _cache.RemoveByTagAsync(tag, cancellationToken);

    public ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default)
        => _cache.RemoveAsync(key, cancellationToken);
}
```

#### No-op implementation (local dev / tests, parallels Mock services)

```csharp
internal sealed class NoOpGetEndpointCache : IGetEndpointCache
{
    public ValueTask<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, ValueTask<T>> factory,
        TimeSpan _,
        IReadOnlyCollection<string>? __ = null,
        CancellationToken ct = default)
        => factory(ct);

    public ValueTask RemoveByTagAsync(string tag, CancellationToken ct = default) => ValueTask.CompletedTask;
    public ValueTask RemoveAsync(string key, CancellationToken ct = default) => ValueTask.CompletedTask;
}
```

#### DI registration (mirrors the conditional Mock↔Azure pattern)

```csharp
// In both Startup.cs files (frontend + API)
var cachingEnabled = Configuration.GetValue("App:Cache:Enabled", defaultValue: true);
if (cachingEnabled)
{
    services.AddMemoryCache(options =>
    {
        options.SizeLimit = 50_000; // bounded; prevents unbounded growth on App Service
    });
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
```

#### Cache-key helper

```csharp
// src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs (extended)
public static class CacheKeys
{
    public const string Version = "v1";
    public const string ConcertsTag = "concerts";

    public const string UpcomingConcerts = $"rc:{Version}:concerts:upcoming";
    public const string AllConcerts      = $"rc:{Version}:concerts:all";

    public static string Concert(int id)         => $"rc:{Version}:concerts:{id}";
    public static string ConcertTag(int id)      => $"concert:{id}";
    public static string Tickets(string userId)  => $"rc:{Version}:tickets:{userId}";
    public static string TicketsTag(string uid)  => $"tickets:{uid}";
    public static string Search(string normQ)    => $"rc:{Version}:concerts:search:{normQ}";
}
```

#### API controller GET — cached (`ConcertController.GetAsync`)

```csharp
[HttpGet("{id:int}")]
public async Task<ActionResult<Concert>> GetAsync(
    int id,
    [FromServices] IGetEndpointCache cache,
    CancellationToken ct)
{
    var concert = await cache.GetOrCreateAsync(
        CacheKeys.Concert(id),
        async innerCt => await _repository.GetConcertByIdAsync(id, innerCt),
        absoluteExpiration: TimeSpan.FromMinutes(5),
        tags: new[] { CacheKeys.ConcertsTag, CacheKeys.ConcertTag(id) },
        cancellationToken: ct);

    if (concert is null) return NotFound();

    // Live availability count is intentionally NOT cached — keep it fresh.
    concert.NumberOfTicketsForSale = await _repository.CountAvailableTicketsAsync(id, ct);
    return Ok(concert);
}
```

#### API controller GET returning `IAsyncEnumerable` — must materialize

```csharp
[HttpGet("upcoming")]
public async Task<ActionResult<IReadOnlyList<Concert>>> GetUpcomingAsync(
    [FromServices] IGetEndpointCache cache,
    CancellationToken ct)
{
    var list = await cache.GetOrCreateAsync(
        CacheKeys.UpcomingConcerts,
        async innerCt => await _repository.GetUpcomingConcertsAsync(innerCt).ToListAsync(innerCt),
        absoluteExpiration: TimeSpan.FromHours(1),
        tags: new[] { CacheKeys.ConcertsTag },
        cancellationToken: ct);

    return Ok(list);
}
```

#### Write-side invalidation (mirrors existing precedent)

```csharp
[HttpPut("{id:int}")]
public async Task<ActionResult<UpdateResult>> UpdateAsync(
    int id, [FromBody] Concert concert,
    [FromServices] IGetEndpointCache cache,
    CancellationToken ct)
{
    var result = await _repository.UpdateConcertAsync(concert, ct);
    if (result.Success)
    {
        await cache.RemoveByTagAsync(CacheKeys.ConcertsTag, ct);
        await cache.RemoveByTagAsync(CacheKeys.ConcertTag(id), ct);
    }
    return Ok(result);
}
```

#### User-specific GET — key includes user id

```csharp
[HttpGet]
public async Task<IActionResult> Index(
    [FromServices] IGetEndpointCache cache,
    CancellationToken ct)
{
    var userId = User.GetUniqueId();
    var tickets = await cache.GetOrCreateAsync(
        CacheKeys.Tickets(userId),
        innerCt => new ValueTask<IReadOnlyList<Ticket>>(_api.GetTicketsAsync(userId, innerCt)),
        absoluteExpiration: TimeSpan.FromMinutes(2),
        tags: new[] { CacheKeys.TicketsTag(userId) },
        cancellationToken: ct);

    return View(tickets);
}
```

#### `[OutputCache]` complement for anonymous public endpoints (frontend)

```csharp
// Startup.cs (frontend)
services.AddOutputCache(options =>
{
    options.AddBasePolicy(b => b.NoCache()); // safe default
    options.AddPolicy("ConcertList", b => b
        .Expire(TimeSpan.FromMinutes(10))
        .SetVaryByQuery("page", "pageSize")
        .Tag("concerts"));
    options.AddPolicy("ConcertDetails", b => b
        .Expire(TimeSpan.FromMinutes(5))
        .SetVaryByRouteValue("id")
        .Tag("concerts"));
});
// app.UseOutputCache(); after UseRouting / before UseEndpoints

// Controller actions
[HttpGet, OutputCache(PolicyName = "ConcertList")]
public async Task<IActionResult> Index(...) { ... }
```

### API and Schema Documentation

* `HybridCache` API reference: <https://learn.microsoft.com/dotnet/api/microsoft.extensions.caching.hybrid.hybridcache>
* `OutputCacheAttribute`: <https://learn.microsoft.com/dotnet/api/microsoft.aspnetcore.outputcaching.outputcacheattribute>
* `MemoryCacheOptions.SizeLimit`: <https://learn.microsoft.com/dotnet/api/microsoft.extensions.caching.memory.memorycacheoptions.sizelimit>

### Configuration Examples

```json
// appsettings.json (both projects)
{
  "App": {
    "Cache": {
      "Enabled": true,
      "DefaultAbsoluteExpirationMinutes": 10
    }
  }
}
```

## Technical Scenarios

### Selected — `HybridCache` (in-memory L1 only) wrapped in `IGetEndpointCache`, with `[OutputCache]` for anonymous public endpoints

A small `IGetEndpointCache` abstraction sits in `Relecloud.Web.Models.Caching` and is consumed by every GET action that should be cached. The implementation delegates to Microsoft's `HybridCache` (configured with L1 only — no `IDistributedCache` registered for this scope) which provides built-in stampede protection (`GetOrCreateAsync` single-flights concurrent callers per key) and built-in tag invalidation (`RemoveByTagAsync`). For anonymous public GETs (concert list, details, search) on the frontend, ASP.NET Core 8 `[OutputCache]` is layered on top to short-circuit the entire MVC pipeline. The conditional Mock↔Real DI pattern is preserved with a `NoOpGetEndpointCache` registered when `App:Cache:Enabled = false` (used by tests and pure-mock local runs).

**Requirements:**

* Microsoft-shipped, supported on .NET 8 (NuGet `Microsoft.Extensions.Caching.Hybrid`).
* Built-in stampede protection (the #1 risk of naïve `IMemoryCache` in ASP.NET Core).
* Built-in tag-based invalidation that maps cleanly onto the existing Create/Update/Delete write methods.
* Same API works once an `IDistributedCache` (Azure Managed Redis, already provisioned in IaC) is added later — zero controller changes.
* Aligns with the existing repository-layer cache-aside precedent in `SqlDatabaseConcertRepository`.

**Preferred Approach:**

* Add `IGetEndpointCache` + `HybridGetEndpointCache` + `NoOpGetEndpointCache` to `Relecloud.Web.Models/Caching/`.
* Register conditionally in both Startups (`AddMemoryCache(SizeLimit=50_000)` + `AddHybridCache(...)`).
* Extend `CacheKeys` with versioned key helpers and tag constants (project-scoped to API; mirror minimal helper in frontend if needed).
* Wrap every cacheable GET action with `cache.GetOrCreateAsync(...)`; skip user/session-only endpoints (Cart, Auth, admin Edit forms) and binary endpoints (TicketImage).
* On every write controller action, call `cache.RemoveByTagAsync(...)` immediately after a successful result.
* Add `[OutputCache]` policies on the frontend's anonymous public GETs (concert list, details, search, suggest) for an extra short-circuit win.
* Telemetry: `PostEvictionCallback` + simple hit/miss `Counter<long>` via `System.Diagnostics.Metrics` so App Insights surfaces cache effectiveness.

```text
src/
  Relecloud.Web.Models/
    Caching/
      IGetEndpointCache.cs            # NEW
      HybridGetEndpointCache.cs       # NEW
      NoOpGetEndpointCache.cs         # NEW
  Relecloud.Web.CallCenter/
    Startup.cs                        # MODIFIED — register cache services + AddOutputCache
    Controllers/
      ConcertController.cs            # MODIFIED — wrap GETs, add [OutputCache] policies
      TicketController.cs             # MODIFIED — wrap GET with user-keyed cache
  Relecloud.Web.CallCenter.Api/
    Startup.cs                        # MODIFIED — register cache services
    Infrastructure/
      CacheKeys.cs                    # MODIFIED — add helpers and tag constants
    Controllers/
      ConcertController.cs            # MODIFIED — wrap GETs, invalidate on writes
      TicketController.cs             # MODIFIED — wrap user-keyed GET, invalidate on PurchaseTickets
      UserController.cs               # MODIFIED — invalidate user cache on profile update
```

```mermaid
sequenceDiagram
    participant Client
    participant Controller
    participant Cache as IGetEndpointCache (HybridCache)
    participant Repo as Repository / API

    Client->>Controller: GET /api/Concert/42
    Controller->>Cache: GetOrCreateAsync("rc:v1:concerts:42")
    alt Cache hit
        Cache-->>Controller: cached Concert
    else Cache miss (single-flight)
        Cache->>Repo: factory() — DB or HTTP call
        Repo-->>Cache: Concert
        Cache-->>Controller: Concert (also stored)
    end
    Controller-->>Client: 200 OK Concert

    Note over Controller,Cache: Later — write path
    Client->>Controller: PUT /api/Concert/42
    Controller->>Repo: UpdateConcertAsync
    Repo-->>Controller: UpdateResult.Success
    Controller->>Cache: RemoveByTagAsync("concerts"), RemoveByTagAsync("concert:42")
    Controller-->>Client: 200 OK UpdateResult
```

**Implementation Details:**

* **Why HybridCache over plain `IMemoryCache`:** stampede protection and tag invalidation are first-class; without HybridCache they require `SemaphoreSlim` dictionaries and `CancellationChangeToken` plumbing in every controller.
* **Why HybridCache over FusionCache:** Microsoft-shipped, fewer dependencies, and the project's `Microsoft.Extensions.*` idiom makes HybridCache the lower-friction choice. FusionCache's extras (eager refresh, fail-safe, backplane) are not required for the in-memory-only scope.
* **Why HybridCache over `[OutputCache]` alone:** Output Caching only handles whole-response, anonymous endpoints; it cannot cache user-specific reads or the materialized DTO that `ConcertController.GetAsync` post-processes for live availability. We use both — Output Caching for anonymous endpoints, HybridCache for everything else.
* **`SizeLimit` on `MemoryCache`:** required to prevent unbounded growth on long-lived App Service workers.
* **TTL strategy:** absolute expirations only; sliding can cause unbounded residency. Catalog 60 min, details 5 min, search 2 min, user-specific 2 min (per the inventory table).
* **Multi-instance consistency:** explicitly accepted as eventually consistent up to the TTL. When this becomes unacceptable, enable Azure Managed Redis as L2 by adding `AddStackExchangeRedisCache(...)` — no controller changes required.
* **Security:** never include attacker-controlled headers in keys; Output Caching policies use explicit `SetVaryByQuery` allow-lists; no caching of authenticated/sensitive payloads under shared keys.

#### Considered Alternatives

* **Plain `IMemoryCache`** — rejected: missing stampede protection and tag invalidation; would require us to rebuild what HybridCache already gives us. Acceptable only if the team forbids any new package.
* **`[ResponseCache]` + Response Caching middleware** — rejected: relies on client/proxy honoring HTTP cache headers, bypasses authenticated requests, and does nothing for the API → DB hop. Wrong layer for the goal.
* **`[OutputCache]` alone for everything** — rejected as the *sole* solution: cannot cache user-specific or DTO-shaped reads (e.g., live `NumberOfTicketsForSale` post-processing in `ConcertController.GetAsync`). Used as a complement, not a replacement.
* **`LazyCache`** — rejected: last release 2021; the author now recommends HybridCache. No tag invalidation.
* **`FusionCache`** — strong runner-up; rejected for *this* in-memory-only scope because its differentiators (backplane, fail-safe, eager refresh, soft/hard timeouts) only pay off with an L2 cache. Reconsider when Redis L2 is enabled if HybridCache's options prove insufficient.
* **`EasyCaching`** — rejected: provider-abstraction value is moot when we deliberately constrain to in-memory; less idiomatic for new ASP.NET Core 8 code.
* **`CacheManager`** — rejected: ecosystem has moved on; no compelling reason vs HybridCache. (Prior research treated it as unmaintained; v3.0 actually shipped Feb 2026 — but it still adds nothing over HybridCache for this scenario.)
