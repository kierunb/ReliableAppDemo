<!-- markdownlint-disable-file -->

# Research: In-memory caching best practices for ASP.NET Core 8 (Reliable Web App pattern)

## Scope and inputs

* Target: ASP.NET Core 8 web app following the Azure Reliable Web App (RWA) pattern (Relecloud-style: MVC frontend → REST API → SQL/Search/Blob).
* Audience: implementer adding `IMemoryCache` (and optionally `HybridCache` / Output Caching) to the existing codebase.
* Goal: actionable principles + minimal code/config snippets + first-party citations.

Primary first-party sources (all on `learn.microsoft.com`):

* Cache-Aside pattern — <https://learn.microsoft.com/azure/architecture/patterns/cache-aside>
* Reliable Web App pattern for .NET (caching guidance) — <https://learn.microsoft.com/azure/architecture/web-apps/guides/enterprise-app-patterns/reliable-web-app/dotnet/guidance>
* Cache in-memory in ASP.NET Core — <https://learn.microsoft.com/aspnet/core/performance/caching/memory>
* Overview of caching in ASP.NET Core — <https://learn.microsoft.com/aspnet/core/performance/caching/overview>
* Output caching middleware — <https://learn.microsoft.com/aspnet/core/performance/caching/output>
* HybridCache library in ASP.NET Core — <https://learn.microsoft.com/aspnet/core/performance/caching/hybrid>
* Caching in .NET (extensions guide) — <https://learn.microsoft.com/dotnet/core/extensions/caching>
* Detect changes with change tokens — <https://learn.microsoft.com/aspnet/core/fundamentals/change-tokens>
* Working with Data in ASP.NET Core Apps (caching) — <https://learn.microsoft.com/dotnet/architecture/modern-web-apps-azure/work-with-data-in-asp-net-core-apps>

Repository context: `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/` (data layer), `src/Relecloud.Web.CallCenter.Api/Startup.cs` (DI registration), shared models in `src/Relecloud.Web.Models/`.

---

## 1. Cache-aside (read-through) pattern

**Principle.** App reads cache first; on miss, loads from data store, writes to cache, returns to caller. On write, update store then invalidate the cache entry. The pattern is the canonical fit for the RWA .NET guidance and is the only data-load pattern explicitly recommended there ([RWA for .NET — Code guidance](https://learn.microsoft.com/azure/architecture/web-apps/guides/enterprise-app-patterns/reliable-web-app/dotnet/guidance#code-guidance), [Cache-Aside pattern](https://learn.microsoft.com/azure/architecture/patterns/cache-aside)).

**When to apply.** Read-heavy data that is expensive to compute or fetch and tolerates some staleness (catalog listings, concert details, lookup tables). Avoid for: highly dynamic per-request data, sensitive data shared across users, scenarios where most requests miss ([Cache-Aside — When to use](https://learn.microsoft.com/azure/architecture/patterns/cache-aside#problems-and-considerations)).

**Sequence (read path + write invalidation).**

```mermaid
sequenceDiagram
    autonumber
    participant Client
    participant App as ASP.NET Core API
    participant Cache as IMemoryCache
    participant DB as SQL Database

    Client->>App: GET /concerts/upcoming
    App->>Cache: TryGetValue("concerts:upcoming:v1")
    alt Cache hit
        Cache-->>App: cached list
    else Cache miss
        App->>DB: SELECT upcoming concerts
        DB-->>App: rows
        App->>Cache: Set("concerts:upcoming:v1", value, TTL)
    end
    App-->>Client: 200 OK (list)

    Note over Client,DB: Write path
    Client->>App: POST /concerts (new concert)
    App->>DB: INSERT
    App->>Cache: Remove("concerts:upcoming:v1")
    App-->>Client: 201 Created
```

**Code sketch (matches RWA reference repo style).**

```csharp
public async Task<IReadOnlyList<Concert>> GetUpcomingConcertsAsync(int count)
{
    return await _cache.GetOrCreateAsync(CacheKeys.UpcomingConcerts, async entry =>
    {
        entry.SetAbsoluteExpiration(TimeSpan.FromHours(1));
        entry.SetSize(count); // required when SizeLimit is set
        return await _db.Concerts.Where(c => c.StartTime > DateTime.UtcNow)
                                 .OrderBy(c => c.StartTime).Take(count).ToListAsync();
    });
}
```

---

## 2. Cache key design

**Principle.** Keys must uniquely and safely identify the cached value across all dimensions that affect the response, and must not collide across deploys or tenants.

* **Per-route + per-query-string.** Include normalized route and the bound query parameters that affect output. Output Caching does this by default for the URL (scheme/host/port/path/query) and lets you trim with `SetVaryByQuery` ([Output caching — Specify the cache key](https://learn.microsoft.com/aspnet/core/performance/caching/output#specify-the-cache-key)).
* **Per-user vs shared.** Default to **shared** for anonymous, deterministic data. Vary by user id only when the response is genuinely user-specific (preferences, recommendations). Never key shared cache entries on user-influenced strings without normalization — *don't* insert arbitrary user input into the key ([Cache guidelines](https://learn.microsoft.com/aspnet/core/performance/caching/memory#cache-guidelines)).
* **Versioning to avoid poisoning across deploys.** Embed a schema/build version (e.g., `v3` or `BuildId`) in the prefix so a new deploy can't read a stale-shaped object that an earlier instance wrote — important during rolling restarts on App Service.

**Convention used in this repo (extend it).**

```csharp
public static class CacheKeys
{
    private const string V = "v1"; // bump on shape changes / breaking deploys
    public static readonly string UpcomingConcerts = $"concerts:{V}:upcoming";
    public static string ConcertDetails(int id) => $"concerts:{V}:detail:{id}";
    public static string SearchResults(string normalizedQuery, int page) =>
        $"search:{V}:{normalizedQuery}:p{page}";
}
```

Source: `src/Relecloud.Web.CallCenter.Api/Infrastructure/` already follows this naming style.

---

## 3. Expiration strategy: absolute vs sliding

**Principle.** Use **absolute** expiration to bound staleness deterministically; use **sliding** to keep hot items resident. Combine them when you want hot items to stay but never live longer than X (`SetAbsoluteExpiration` + `SetSlidingExpiration`).

* Sliding alone risks unbounded staleness if items keep being touched ([Cache in-memory — Use IMemoryCache](https://learn.microsoft.com/aspnet/core/performance/caching/memory#use-imemorycache)).
* The pattern guidance warns: not too short (causes thrash) and not too long (stale data) ([Cache-Aside — Lifetime](https://learn.microsoft.com/azure/architecture/patterns/cache-aside#problems-and-considerations)).

**Recommended TTLs for a ticketing API (starting points; tune from telemetry).**

| Endpoint class | Example | Absolute | Sliding | Notes |
|---|---|---|---|---|
| Catalog list (slow-changing) | `GET /concerts/upcoming` | 60 min | — | RWA reference uses 1 hour and invalidates on writes |
| Detail (medium volatility) | `GET /concerts/{id}` | 10–15 min | 5 min | Bound by absolute, keep hot ones resident |
| Search results | `GET /search?q=...` | 2–5 min | — | Short TTL; query space is large |
| Lookups / reference data | venues, categories | 12–24 h | — | Invalidate explicitly on admin changes |
| Per-user (cart, profile) | — | **do not cache server-side** | — | See §8 |

```csharp
new MemoryCacheEntryOptions()
    .SetAbsoluteExpiration(TimeSpan.FromMinutes(15))
    .SetSlidingExpiration(TimeSpan.FromMinutes(5))
    .SetPriority(CacheItemPriority.Normal)
    .SetSize(1);
```

---

## 4. Memory pressure: `SizeLimit` / `Size`, eviction callbacks

**Principle.** ASP.NET Core does **not** trim `IMemoryCache` based on system memory pressure — the developer must bound it ([Cache in-memory — SizeLimit](https://learn.microsoft.com/aspnet/core/performance/caching/memory#use-setsize,-size,-and-sizelimit-to-limit-cache-size)).

* If `MemoryCacheOptions.SizeLimit` is set, **every entry must declare `Size`** (via `SetSize` or `Size`) or the add will throw. Units are arbitrary (e.g., 1 == one entry; or string length).
* Do not call `SetSize`/`SizeLimit` on the **shared** DI `IMemoryCache` — other libraries (e.g., EF Core internal cache) won't set sizes and will fail. Use a **dedicated singleton** wrapper for size-limited usage ([Cache in-memory — Use IMemoryCache warning](https://learn.microsoft.com/aspnet/core/performance/caching/memory#use-imemorycache), [EF Core — Memory Cache integration](https://learn.microsoft.com/ef/core/performance/advanced-performance-topics#memory-cache-integration)).
* `MemoryCache.Compact(0.25)` evicts ~25% by priority/expiration order ([Compact docs](https://learn.microsoft.com/aspnet/core/performance/caching/memory#use-setsize,-size,-and-sizelimit-to-limit-cache-size)).
* Use **`PostEvictionCallbacks`** for diagnostics or to release native resources ([Cache in-memory — Additional notes](https://learn.microsoft.com/aspnet/core/performance/caching/memory#additional-notes)).

```csharp
public sealed class RelecloudCache(IOptions<RelecloudCacheOptions> opts)
{
    public MemoryCache Inner { get; } = new(new MemoryCacheOptions
    {
        SizeLimit = opts.Value.MaxEntries // e.g., 5_000
    });
}

entry.RegisterPostEvictionCallback((key, value, reason, _) =>
    _logger.LogDebug("Cache evict {Key} reason={Reason}", key, reason));
```

---

## 5. Cache stampede / thundering herd

**Principle.** When a hot key expires, N concurrent requests all miss and all hit the origin simultaneously. `IMemoryCache.GetOrCreateAsync` does **not** deduplicate — multiple threads can run the factory (the docs explicitly warn this) ([Cache in-memory — Additional notes](https://learn.microsoft.com/aspnet/core/performance/caching/memory#additional-notes)).

**Mitigations.**

* **Per-key locking** with `SemaphoreSlim` keyed by cache key (simple and sufficient for `IMemoryCache`).
* **Output Caching middleware** has built-in resource locking by default ([Overview — Output caching](https://learn.microsoft.com/aspnet/core/performance/caching/overview#output-caching)).
* **`HybridCache.GetOrCreateAsync`** combines concurrent calls into a single underlying invocation — built-in stampede protection, even without an `IDistributedCache` ([HybridCache features](https://learn.microsoft.com/aspnet/core/performance/caching/overview#hybridcache)).
* **FusionCache** (third-party) adds *fail-safe* (serve stale on origin failure) and soft/hard TTLs.

```csharp
// HybridCache: stampede-safe in two lines
public Task<Concert> GetAsync(int id, CancellationToken ct) =>
    _cache.GetOrCreateAsync($"concerts:v1:detail:{id}",
        async tk => await _repo.GetConcertAsync(id, tk), cancellationToken: ct);
```

---

## 6. Multi-instance App Service implications

**Principle.** `IMemoryCache` is **per process / per instance**. With horizontal scale-out (App Service Plan with >1 instance, slot swaps, or autoscale), each instance has its own copy → **eventual consistency** between instances ([Cache in-memory intro](https://learn.microsoft.com/aspnet/core/performance/caching/memory), [Cache-Aside — Local caching](https://learn.microsoft.com/azure/architecture/patterns/cache-aside#problems-and-considerations)).

**When eventual consistency is acceptable**

* Read-mostly catalog data with short TTL and tolerated drift between instances (concert list, venues).
* Pure performance optimizations where the source of truth is always the DB.

**When it is not acceptable**

* Per-user session state across requests (use distributed cache or sticky sessions / ARR affinity).
* Inventory / seat-locking decisions — never authoritative from cache; check the DB transactionally.
* Cross-instance invalidation on write — `cache.Remove(key)` only affects the local instance. RWA reference therefore uses Azure Managed Redis as a *shared* L2 ([RWA for .NET — Architecture guidance: Cache](https://learn.microsoft.com/azure/architecture/web-apps/guides/enterprise-app-patterns/reliable-web-app/dotnet/guidance#architecture-guidance)).

**Recommended path for this repo.** Keep `IMemoryCache` as L1 with short TTL + add `HybridCache` backed by Redis (`AddStackExchangeRedisCache`) once a second instance is enabled. `HybridCache` propagates tag/key invalidations through the L2 store ([HybridCache cache storage](https://learn.microsoft.com/aspnet/core/performance/caching/hybrid#serialization)).

---

## 7. Invalidation on writes (POST/PUT/DELETE)

**Principle.** Writes must invalidate every cache key derived from the changed entity. Do this **inside the same service method** that performs the write, after `SaveChangesAsync` succeeds — exactly the pattern used by the RWA reference (`CreateConcertAsync`, `UpdateConcertAsync` call `cache.Remove(CacheKeys.UpcomingConcerts)`) ([RWA — Code guidance](https://learn.microsoft.com/azure/architecture/web-apps/guides/enterprise-app-patterns/reliable-web-app/dotnet/guidance#code-guidance)).

**Patterns.**

* **Explicit `Remove(key)`** — simplest and used in this repo today.
* **`CancellationChangeToken`** to evict a *group* of related entries at once ([Working with Data — Caching](https://learn.microsoft.com/dotnet/architecture/modern-web-apps-azure/work-with-data-in-asp-net-core-apps#caching), [Cache dependencies](https://learn.microsoft.com/aspnet/core/performance/caching/memory#cache-dependencies)).
* **Tag-based invalidation** — first-class in `HybridCache` (`RemoveByTagAsync`) and in Output Caching (`EvictByTagAsync`). Tag invalidation in HybridCache is *logical* (next read treats tagged entries as miss) ([HybridCache — Remove by tag](https://learn.microsoft.com/aspnet/core/performance/caching/hybrid#remove-cache-entries-by-tag), [Output caching — Tags](https://learn.microsoft.com/aspnet/core/performance/caching/output#use-tags-to-evict-cache-entries)).
* **`IChangeToken` from `IFileProvider` / Options** for config-driven invalidation ([Change tokens](https://learn.microsoft.com/aspnet/core/fundamentals/change-tokens#example-uses-of-change-tokens-in-aspnet-core)).

```csharp
// CancellationChangeToken: cancel once → all dependent entries evict.
var cts = new CancellationTokenSource();
_cache.Set("concerts:cts", cts);
_cache.Set(CacheKeys.UpcomingConcerts, value, new MemoryCacheEntryOptions()
    .AddExpirationToken(new CancellationChangeToken(cts.Token)));
// On write:
_cache.Get<CancellationTokenSource>("concerts:cts")?.Cancel();
```

---

## 8. Authentication interplay

**Principle.** Never store authenticated, user-specific responses under a *shared* key — that is a classic cache poisoning / IDOR-style data leak.

* Output caching's default policy explicitly **does not cache authenticated requests** and does not cache responses that set cookies ([Output caching — Default policy](https://learn.microsoft.com/aspnet/core/performance/caching/output#default-output-caching-policy)).
* If user-specific caching is truly required, vary by a stable, non-tamperable identifier (e.g., the user's object id from `ClaimsPrincipal`), not by display name or email.
* **Prefer not to cache** cart, profile, order history, payment artifacts — the consistency cost outweighs the latency win, and cache poisoning risk is real.
* For Microsoft.Identity.Web token cache, follow the dedicated guidance (L1/L2, encryption at rest in distributed cache) ([Token cache in Microsoft.Identity.Web](https://learn.microsoft.com/entra/msidweb/authentication/token-cache-overview#advanced-configuration)).

```csharp
// If you must: always include the user id in the key.
var key = $"recs:v1:user:{User.FindFirstValue(ClaimTypes.NameIdentifier)}";
```

---

## 9. Reliable Web App pattern guidance for .NET — caching section

The RWA for .NET guide prescribes the **Cache-Aside pattern** as one of the three core code patterns (with Retry and Circuit Breaker) and specifies four practices ([RWA for .NET — Implement Cache-Aside](https://learn.microsoft.com/azure/architecture/web-apps/guides/enterprise-app-patterns/reliable-web-app/dotnet/guidance#code-guidance)):

1. **Configure a cache.** Production uses Azure Managed Redis via `AddStackExchangeRedisCache`; local/dev falls back to `AddDistributedMemoryCache`. This matches the existing `Relecloud.Web.CallCenter.Api/Startup.cs` "if connection string then real, else mock" convention.
2. **Cache high-need data.** Apply cache-aside to the hottest read paths first (e.g., upcoming concerts page).
3. **Keep cache data fresh.** Bound TTLs (RWA uses 1 hour) and refresh on write.
4. **Ensure data consistency.** Invalidate the relevant cache keys immediately after each `SaveChangesAsync`.

The RWA architecture rationale also lists *external data store* (offload), *non-sticky sessions*, and *unified cache location* as reasons to add a shared cache — implying in-memory alone is insufficient once horizontally scaled ([RWA — Architecture guidance: Cache](https://learn.microsoft.com/azure/architecture/web-apps/guides/enterprise-app-patterns/reliable-web-app/dotnet/guidance#architecture-guidance)).

---

## 10. Output Caching vs `IMemoryCache` — decision guide

From the [ASP.NET Core caching overview](https://learn.microsoft.com/aspnet/core/performance/caching/overview) and [Output caching middleware](https://learn.microsoft.com/aspnet/core/performance/caching/output):

| Aspect | `IMemoryCache` | Output Caching |
|---|---|---|
| Caches | Arbitrary objects (entities, DTOs) | Full HTTP responses |
| Granularity | Inside a service / repository | Per endpoint / route |
| Key control | Explicit, app-defined | URL by default; `VaryByQuery`/`VaryByHeader`/`VaryByValue` |
| Stampede protection | None (opt-in via locking) | Built-in resource locking by default |
| Auth handling | Manual | Default policy skips authenticated + Set-Cookie responses |
| Storage | In-process only | In-process default; **`AddStackExchangeRedisOutputCache`** for shared store |
| Invalidation | `Remove`, `ChangeToken` | Tags + `IOutputCacheStore.EvictByTagAsync` |
| Best for | Read-through repository cache (cache-aside) | Anonymous, idempotent GET endpoints whose body rarely changes |

**Rule of thumb.** Use `IMemoryCache` (or `HybridCache`) inside the data layer — it composes well with EF Core, Polly, and per-tenant logic. Layer **Output Caching** on top for anonymous public GETs (e.g., `/concerts`, `/venues`) to cut middleware + serialization cost. Do not output-cache authenticated endpoints.

```csharp
// Program.cs / Startup.cs
builder.Services.AddOutputCache(o =>
{
    o.AddBasePolicy(p => p.Expire(TimeSpan.FromMinutes(1)));
    o.AddPolicy("concerts", p => p.Expire(TimeSpan.FromMinutes(5)).Tag("concerts"));
});
app.UseOutputCache();
app.MapGet("/concerts", ...).CacheOutput("concerts");
```

---

## 11. Observability

**Principle.** A cache you can't measure will silently rot (low hit ratio, runaway memory, mass evictions on deploy).

* **.NET 9** introduced built-in metrics for `Microsoft.Extensions.Caching.Memory`. **In .NET 8** these built-in counters do **not** exist — emit your own via `System.Diagnostics.Metrics.Meter` (counters: `cache.hits`, `cache.misses`, `cache.evictions`; histogram: `cache.factory.duration`).
* **HybridCache** exposes its own metrics and tracing through standard `Meter`/`ActivitySource` instrumentation; pick them up with the OpenTelemetry .NET SDK by adding the relevant meter name to `MeterProviderBuilder.AddMeter(...)`.
* **OpenTelemetry hooks**: instrument the factory delegate as an `Activity` so `GetOrCreateAsync` shows up alongside DB calls in Application Insights traces.
* **`PostEvictionCallback`** is the cheapest hook to count evictions by reason (`Expired`, `Capacity`, `Replaced`, `TokenExpired`) ([Additional notes](https://learn.microsoft.com/aspnet/core/performance/caching/memory#additional-notes)).

```csharp
private static readonly Meter Meter = new("Relecloud.Cache", "1.0");
private static readonly Counter<long> Hits = Meter.CreateCounter<long>("cache.hits");
private static readonly Counter<long> Misses = Meter.CreateCounter<long>("cache.misses");
```

---

## 12. Security / OWASP considerations

**Principles.**

* **Don't cache sensitive data** (PII, payment, tokens, anything subject to row-level authorization). Cache-Aside docs explicitly call this out as a "not suitable" scenario ([Cache-Aside — When not to use](https://learn.microsoft.com/azure/architecture/patterns/cache-aside#problems-and-considerations)).
* **Never insert untrusted user input verbatim into cache keys** — risks unbounded memory growth (DoS) and key collisions. Normalize, allow-list, and bound length ([Cache guidelines](https://learn.microsoft.com/aspnet/core/performance/caching/memory#cache-guidelines)).
* **Cache poisoning via `Vary` / headers.** When using `SetVaryByHeader`, only vary by headers you trust the gateway to normalize/strip (e.g., `Accept-Language`). Varying by attacker-controlled headers (`X-Forwarded-Host`, `User-Agent`) lets an attacker plant a poisoned variant another user will receive.
* **HTTP response splitting.** Never cache content that includes unencoded user input in headers; an injected `\r\n` becomes part of every subsequent cached response. Use framework header APIs (which encode) and `JsonSerializer` for bodies — never `string.Concat` headers.
* **Antiforgery and auth interplay.** The antiforgery system sets `Cache-Control: no-cache, Pragma: no-cache` precisely to prevent cached forms — respect it; don't override at the proxy ([Response caching troubleshooting](https://learn.microsoft.com/aspnet/core/performance/caching/middleware#troubleshooting)).
* **Encrypt distributed token caches at rest** when using Microsoft.Identity.Web with Redis/SQL ([Token cache — encryption](https://learn.microsoft.com/entra/msidweb/authentication/token-cache-overview#advanced-configuration)).

---

## Recommended pattern checklist for this repo

1. Apply Cache-Aside in the API repository layer (`SqlDatabaseConcertRepository`) for read-heavy endpoints (upcoming concerts, concert details, venues), following the existing `CacheKeys` convention.
2. Use a versioned key prefix (e.g., `concerts:v1:...`) and bump the version on any cached-shape change so rolling deploys cannot read stale-shaped objects.
3. Set **absolute** expirations as the primary TTL (catalog 60 min, detail 10–15 min, search 2–5 min); add sliding only where hot-item residency clearly helps; never leave entries unbounded.
4. Register a **dedicated** `MemoryCache` singleton with `SizeLimit` for app-owned caching; keep the DI `IMemoryCache` shared with EF Core unbounded — never mix size-limited and size-less consumers on the same instance.
5. Invalidate inside every write method (`Create*Async`/`Update*Async`/`Delete*Async`) immediately after `SaveChangesAsync`, mirroring the RWA reference (`cache.Remove(CacheKeys.UpcomingConcerts)`).
6. Group related entries with `CancellationChangeToken` (or HybridCache tags) so one write can evict a family of keys (e.g., all `concerts:v1:*`).
7. Protect against stampede: wrap `IMemoryCache` reads with per-key `SemaphoreSlim` *or* migrate hot endpoints to `HybridCache.GetOrCreateAsync` for built-in protection.
8. Treat `IMemoryCache` as L1 only — once App Service runs >1 instance, add Azure Managed Redis as L2 via `HybridCache` + `AddStackExchangeRedisCache`, matching the RWA architecture.
9. Never cache authenticated, user-specific responses (cart, profile, orders) under shared keys; if user-specific caching is required, key by `ClaimTypes.NameIdentifier` and keep TTLs short.
10. Add **Output Caching** on anonymous public GETs (`/concerts`, `/venues`) with explicit `VaryByQuery` allow-lists; it gives you free stampede protection and skips authenticated requests by default.
11. Emit cache telemetry from day one: hit/miss counters via `System.Diagnostics.Metrics`, `PostEvictionCallback` for eviction reasons, and `Activity` spans around factory delegates so cache misses appear in Application Insights traces.
12. Security gate every cache key and policy: no untrusted input in keys, no `Vary` on attacker-controlled headers, no caching of sensitive data, and respect antiforgery `no-cache` headers in any upstream proxy/Front Door rule.

---

## Open questions / clarifying questions

* Is Azure Managed Redis already provisioned in this environment, or should the recommendation stay strictly in-memory until L2 is added? (Affects whether to recommend `HybridCache` now vs later.)
* Target runtime confirmed as .NET 8 (per `src/global.json`) — should the doc also flag the .NET 9 built-in `IMemoryCache` metrics as a future upgrade trigger? (Currently flagged in §11.)
* Are there per-tenant or per-region data-isolation requirements that would forbid a single shared L2 cache? (Affects key namespacing strategy.)

## Recommended next research (not completed in this session)

* [ ] Benchmark cache hit ratio targets for concert catalog endpoints against current SQL DTU/vCore baseline.
* [ ] Concrete `HybridCache` migration plan for `SqlDatabaseConcertRepository` (interface boundary, serialization choices for `Concert` aggregate).
* [ ] Security review of any existing `Vary` / `VaryByHeader` usage in the MVC frontend (`Relecloud.Web.CallCenter`).
* [ ] OpenTelemetry meter wiring details for `Microsoft.Extensions.Caching.Hybrid` in App Insights exporter.
