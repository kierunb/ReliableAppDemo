<!-- markdownlint-disable-file -->
# In-Memory Caching Options for ASP.NET Core 8 Controller GET Endpoints

Research scope: Deep comparison of built-in and community in-memory caching options for ASP.NET Core 8 controller GET endpoints in the Relecloud Reliable Web App scenario — multi-instance App Service, Polly-wrapped `HttpClient` between `Relecloud.Web.CallCenter` (MVC) and `Relecloud.Web.CallCenter.Api`, Mock-vs-Azure DI pattern, Microsoft Entra ID auth with mostly anonymous catalog browsing + authenticated cart/profile pages.

Status: Complete

Source files reviewed in workspace: `.github/copilot-instructions.md`, `src/Relecloud.Web.CallCenter/Startup.cs`, `src/Relecloud.Web.CallCenter.Api/Startup.cs`.

> Important correction to the brief: `CacheManager` is **not** unmaintained — version `3.0.0` shipped on 2026-02-18 (per [GitHub releases](https://github.com/MichaCo/CacheManager/releases) and [NuGet `CacheManager.Core` 3.0.0](https://www.nuget.org/packages/CacheManager.Core)), with `2.0.0` having shipped in 2024. It is, however, lower-velocity than FusionCache or HybridCache and dropped Memcached, Couchbase, Web, and PerformanceCounters in 2.0.

---

## 1. `IMemoryCache` (Microsoft.Extensions.Caching.Memory)

- **Source / NuGet**: [`Microsoft.Extensions.Caching.Memory`](https://www.nuget.org/packages/Microsoft.Extensions.Caching.Memory) — current stable **10.0.6** (also ships `9.0.x` for .NET 9, `8.0.x` for .NET 8). MIT, owned by Microsoft. Internally a wrapper over `ConcurrentDictionary<TKey,TValue>` ([Caching in .NET](https://learn.microsoft.com/dotnet/core/extensions/caching#in-memory-caching)). Already enabled by `AddControllersWithViews()` / `AddRazorPages()` ([Cache in-memory in ASP.NET Core](https://learn.microsoft.com/aspnet/core/performance/caching/memory)).
- **Programming model — controller GET sample**:

  ```csharp
  // Program.cs
  builder.Services.AddMemoryCache();

  // ConcertController.cs
  [ApiController]
  [Route("api/[controller]")]
  public sealed class ConcertController : ControllerBase
  {
      private readonly IMemoryCache _cache;
      private readonly IConcertRepository _repo;

      public ConcertController(IMemoryCache cache, IConcertRepository repo)
      {
          _cache = cache;
          _repo = repo;
      }

      [HttpGet("{id:int}")]
      public async Task<ActionResult<Concert>> GetConcertById(int id, CancellationToken ct)
      {
          var concert = await _cache.GetOrCreateAsync($"concert:{id}", async entry =>
          {
              entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
              entry.SlidingExpiration = TimeSpan.FromSeconds(60);
              return await _repo.GetConcertAsync(id, ct);
          });
          return concert is null ? NotFound() : Ok(concert);
      }
  }
  ```

- **Stampede protection**: **No.** Docs explicitly call this out: "Multiple requests can find the cached key value empty because the callback hasn't completed. This can result in several threads repopulating the cached item." ([Cache in-memory — Additional notes](https://learn.microsoft.com/aspnet/core/performance/caching/memory#additional-notes)).
- **Invalidation / tagging**: `Remove(key)`; no native tag system. You can compose with `CancellationChangeToken` for grouped eviction.
- **Eviction**: `AbsoluteExpiration`, `AbsoluteExpirationRelativeToNow`, `SlidingExpiration`, `Size`/`SizeLimit` (developer-managed, not memory-pressure based), `Priority` ([API](https://learn.microsoft.com/dotnet/api/microsoft.extensions.caching.memory.icacheentry)). Lazy eviction — happens on cache activity, not via background timer.
- **Distributed support**: None — single-process only. Docs warn: "Apps running on a server farm should ensure sessions are sticky when using the in-memory cache" ([memory caching docs](https://learn.microsoft.com/aspnet/core/performance/caching/memory)).
- **Observability**: Has `GetCurrentStatistics()` (when `TrackStatistics=true`) but no first-class metrics/OpenTelemetry surface.
- **Maintenance / community**: Part of .NET runtime ([`dotnet/runtime`](https://github.com/dotnet/runtime)); 3.2B downloads on NuGet.
- **Pros for Relecloud**: Zero new dependencies; trivial DI; matches existing Mock-vs-Azure pattern (could put a `CachedConcertSearchService` decorator over the HTTP client). Acceptable when each App Service instance independently hitting the API is fine and short TTLs limit divergence.
- **Cons for Relecloud**: No stampede protection means a popular catalog page expiring during a traffic burst can produce a thundering herd of API/DB calls — exactly what the Reliable Web App pattern's resilience guidance discourages. No tag-based invalidation makes coordinated cache-busting (e.g., when a concert is updated) painful. Per-instance only — the multi-instance App Service deployment in `infra/main.bicep` means N copies of every cached object.

---

## 2. ASP.NET Core Response Caching middleware + `[ResponseCache]`

- **Source / NuGet**: Built into `Microsoft.AspNetCore.App` shared framework. Configured via `AddResponseCaching()` / `UseResponseCaching()` ([Response Caching Middleware in ASP.NET Core](https://learn.microsoft.com/aspnet/core/performance/caching/middleware)).
- **Programming model — controller GET sample**:

  ```csharp
  // Program.cs (order matters: UseCors before UseResponseCaching)
  builder.Services.AddResponseCaching();
  builder.Services.AddControllers();
  var app = builder.Build();
  app.UseResponseCaching();
  app.MapControllers();

  [ApiController]
  [Route("api/[controller]")]
  public sealed class ConcertController : ControllerBase
  {
      [HttpGet("upcoming")]
      [ResponseCache(Duration = 60,
                     Location = ResponseCacheLocation.Any,
                     VaryByQueryKeys = new[] { "page", "pageSize" })]
      public ActionResult<IEnumerable<Concert>> GetUpcomingConcerts(int page = 1, int pageSize = 20)
          => Ok(_repo.GetUpcoming(page, pageSize));
  }
  ```

- **Stampede protection**: **No.** It is a passive HTTP cache.
- **Invalidation / tagging**: **No.** Driven by HTTP cache headers (RFC 9111) only. Docs: "Response caching's dependence on HTTP headers leaves you with few options for invalidating cache entries" ([Caching overview](https://learn.microsoft.com/aspnet/core/performance/caching/overview)).
- **Eviction**: Size-bound by `ResponseCachingOptions.SizeLimit` / `MaximumBodySize`; expiration entirely driven by `Cache-Control: max-age` / `s-maxage` / `Expires`.
- **Distributed support**: N/A — middleware caches per-instance in memory. Real distribution comes from honoring headers at upstream caches (Front Door, CDN, browser).
- **Observability**: Standard ASP.NET logging only; no metrics surface.
- **Maintenance / community**: Microsoft, fully supported.
- **Critical limitations** ([Response Caching docs — HTTP headers table](https://learn.microsoft.com/aspnet/core/performance/caching/middleware#http-headers-used-by-response-caching-middleware)):
  - Response **not cached** if `Authorization` header is present → useless for the authenticated cart/profile pages.
  - Response **not cached** if `Set-Cookie` is in the response → ASP.NET Core MVC's anti-forgery and TempData providers commonly emit `Set-Cookie`, silently disabling caching on Razor pages.
  - Server **always honors** the client's `Cache-Control: no-cache` (browsers send `max-age=0` on shift-reload), giving no protection against a misbehaving client ([HTTP-based caching docs](https://learn.microsoft.com/aspnet/core/performance/caching/response#http-based-caching-respects-request-cache-control-directives)).
  - Docs explicitly state it's "typically not beneficial for UI apps such as Razor Pages because browsers generally set request headers that prevent caching" ([Response caching overview](https://learn.microsoft.com/aspnet/core/performance/caching/response)).
- **Pros for Relecloud**: Cheap CDN/proxy hint layer for the public catalog API; pairs well with Azure Front Door which is already in the architecture (`infra/modules/shared-frontdoor.bicep`).
- **Cons for Relecloud**: Will not solve the L1 caching problem on the MVC frontend or in the API — its job is to set headers so something else (Front Door, browser) can cache. Useless for any signed-in flow. Should be considered complementary, not a primary in-process cache.

---

## 3. ASP.NET Core Output Caching middleware + `[OutputCache]`

- **Source / NuGet**: Built into `Microsoft.AspNetCore.App` (.NET 7+). Configure via `AddOutputCache()` / `UseOutputCache()` ([Output caching middleware in ASP.NET Core](https://learn.microsoft.com/aspnet/core/performance/caching/output)). Optional Redis store: [`Microsoft.AspNetCore.OutputCaching.StackExchangeRedis`](https://learn.microsoft.com/azure/redis/aspnet-core-output-cache-provider).
- **Programming model — controller GET sample**:

  ```csharp
  // Program.cs
  builder.Services.AddOutputCache(options =>
  {
      options.AddBasePolicy(b => b.Expire(TimeSpan.FromSeconds(60)));
      options.AddPolicy("Concerts",
          b => b.Expire(TimeSpan.FromMinutes(5))
                .SetVaryByQuery("page", "pageSize")
                .Tag("concerts"));
  });
  var app = builder.Build();
  app.UseOutputCache();
  app.MapControllers();

  [ApiController]
  [Route("api/[controller]")]
  public sealed class ConcertController : ControllerBase
  {
      [HttpGet("upcoming")]
      [OutputCache(PolicyName = "Concerts")]
      public ActionResult<IEnumerable<Concert>> GetUpcoming(int page = 1, int pageSize = 20)
          => Ok(_repo.GetUpcoming(page, pageSize));

      [HttpPost("{id:int}/refresh")]
      public async Task<IActionResult> Invalidate(int id, IOutputCacheStore store, CancellationToken ct)
      {
          await store.EvictByTagAsync("concerts", ct);
          return NoContent();
      }
  }
  ```

- **Stampede protection**: **Yes** — resource locking is on by default ("Resource locking ensures that all requests for a given response wait for the first request to populate the cache" — [Output caching overview](https://learn.microsoft.com/aspnet/core/performance/caching/overview#output-caching)). Disable per-policy with `SetLocking(false)`.
- **Invalidation / tagging**: **Yes** — `[OutputCache(Tags = new[] { "tag-blog" })]` and `IOutputCacheStore.EvictByTagAsync("tag", ct)` ([Output caching — tags](https://learn.microsoft.com/aspnet/core/performance/caching/output#use-tags-to-evict-cache-entries)).
- **Eviction**: Default in-memory store. `OutputCacheOptions.SizeLimit` (default 100 MB), `MaximumBodySize` (64 MB), `DefaultExpirationTimeSpan` (60 s) ([Output caching — limits](https://learn.microsoft.com/aspnet/core/performance/caching/output#limits)). `VaryByQuery`, `VaryByHeader`, `VaryByRouteValue`, `VaryByValue`. Cache revalidation via `ETag` / `If-None-Match` (304 responses).
- **Distributed support**: Default = in-memory per-instance. **Docs explicitly do not recommend `IDistributedCache`** as backing store (no atomic ops needed for tagging). Recommended Redis path is the dedicated `Microsoft.AspNetCore.OutputCaching.StackExchangeRedis` package, or a custom `IOutputCacheStore` ([Output caching — cache storage](https://learn.microsoft.com/aspnet/core/performance/caching/output#cache-storage)).
- **Observability**: ASP.NET logging; no first-class metrics. Default policy ignores authenticated requests (good defensive default for the cart/profile flows).
- **Maintenance / community**: Microsoft, fully supported.
- **Pros for Relecloud**: Server-controlled (ignores client `Cache-Control: no-cache`); built-in stampede protection; tag invalidation supports the "concert was updated, evict its pages" use case naturally; clean migration story to Redis without changing controllers; default policy already excludes authenticated requests, matching the public-vs-authenticated split. Best ergonomic fit when caching whole controller GET responses.
- **Cons for Relecloud**: Caches the **rendered response body**, not domain objects — if the same `Concert` is needed by multiple endpoints (e.g., detail view + ticket-purchase guard), each endpoint caches its own copy. Doesn't help cache `HttpClient` results inside MVC frontend services such as `RelecloudApiConcertSearchService`. Per-instance unless you add Redis. Tag eviction requires either Redis output cache or a custom store + backplane to fan out across App Service instances.

---

## 4. `HybridCache` (Microsoft.Extensions.Caching.Hybrid)

- **Source / NuGet**: [`Microsoft.Extensions.Caching.Hybrid`](https://www.nuget.org/packages/Microsoft.Extensions.Caching.Hybrid) — current stable **10.5.0** (lives in `dotnet/extensions`). GA in .NET 9; targets `net8.0` / `netstandard2.0` / `net462`, so usable from the `net8.0` Relecloud projects today ([HybridCache library docs](https://learn.microsoft.com/aspnet/core/performance/caching/hybrid)).
- **Programming model — controller GET sample**:

  ```csharp
  // Program.cs
  builder.Services.AddHybridCache(options =>
  {
      options.DefaultEntryOptions = new HybridCacheEntryOptions
      {
          Expiration = TimeSpan.FromMinutes(10),       // L2 + L1 expiration
          LocalCacheExpiration = TimeSpan.FromMinutes(2) // L1 cap
      };
  });
  // optional L2:
  builder.Services.AddStackExchangeRedisCache(o =>
      o.Configuration = builder.Configuration.GetConnectionString("Redis"));

  [ApiController]
  [Route("api/[controller]")]
  public sealed class ConcertController : ControllerBase
  {
      private readonly HybridCache _cache;
      private readonly IConcertRepository _repo;
      public ConcertController(HybridCache cache, IConcertRepository repo)
          => (_cache, _repo) = (cache, repo);

      [HttpGet("{id:int}")]
      public ValueTask<Concert?> GetConcert(int id, CancellationToken ct) =>
          _cache.GetOrCreateAsync(
              key: $"concert:{id}",
              factory: async ct2 => await _repo.GetConcertAsync(id, ct2),
              tags: new[] { "concerts", $"concert:{id}" },
              cancellationToken: ct);

      [HttpPost("{id:int}/refresh")]
      public ValueTask Invalidate(int id, CancellationToken ct) =>
          _cache.RemoveByTagAsync($"concert:{id}", ct);
  }
  ```

- **Stampede protection**: **Yes, built-in** ("`HybridCache` combines concurrent operations, ensuring that all requests for a given response wait for the first request to populate the cache" — [Caching overview](https://learn.microsoft.com/aspnet/core/performance/caching/overview#hybridcache)). The `cancellationToken` exposed to the factory is the **combined** cancellation across all callers.
- **Invalidation / tagging**: **Yes** — `RemoveAsync(key)`, `RemoveByTagAsync(tag)`, plus reserved wildcard `"*"` to invalidate everything ([Caching in .NET — Hybrid](https://learn.microsoft.com/dotnet/core/extensions/caching#hybrid-caching)). **Caveat**: "When invalidating cache entries by key or by tags, they're invalidated in the current server and in the secondary out-of-process storage. However, the in-memory cache in other servers isn't affected." ([HybridCache — cache storage](https://learn.microsoft.com/aspnet/core/performance/caching/hybrid#cache-storage)) — i.e. no built-in backplane for L1 in v10.x.
- **Eviction**: `Expiration` (overall) + `LocalCacheExpiration` (L1 cap) per `HybridCacheEntryOptions`. L1 uses `Microsoft.Extensions.Caching.Memory.MemoryCache` under the hood.
- **Distributed support**: First-class via any `IDistributedCache` implementation (Redis, SQL Server, Cosmos DB, etc.). `IBufferDistributedCache` API for `byte[]`-allocation-free reads with newer providers.
- **Observability**: ASP.NET logging via `ILogger`; no native OpenTelemetry surface (FusionCache has it via integration). `[ImmutableObject(true)]` + `sealed` skips per-call deserialization for performance.
- **Maintenance / community**: Microsoft, in-tree at `dotnet/extensions`, GA, monthly servicing.
- **Pros for Relecloud**: Drop-in service-level cache that replaces both `IMemoryCache` and bespoke `IDistributedCache` plumbing; stampede protection out of the box; tag-based eviction matches the domain (concert/cart/profile groupings); a future move from per-instance L1 to L1+Azure Cache for Redis is a one-line registration change without touching controller code; perfectly matches the project's Mock-vs-Azure DI conditional-registration pattern (no `IDistributedCache` registered = pure L1 mock).
- **Cons for Relecloud**: Tag/key invalidation is **not** automatically broadcast to other servers' L1 — in a multi-instance App Service, divergence persists for `LocalCacheExpiration` unless you add Redis L2 *and* keep `LocalCacheExpiration` short. No native OpenTelemetry/metrics yet (must wrap with custom logging or use FusionCache as the implementation). Works on .NET 8, but conceptually a .NET 9-era API.

---

## 5. `LazyCache`

- **Source / NuGet**: [`alastairtree/LazyCache`](https://github.com/alastairtree/LazyCache) — [`LazyCache` 2.4.0](https://www.nuget.org/packages/LazyCache) (released **2021-09-01**, last release on GitHub `2.4.0.174` Sep 1, 2021); ~1.8k GitHub stars; 52.3M downloads. MIT. Wrapper over `IMemoryCache` + `Lazy<T>`. The README itself now says: *"2025 update — HybridCache is available and part of the framework now and solves most of the same problems as LazyCache. Consider using it in new projects and migrating old projects to use it as Microsoft will likely provide better long term support."*
- **Programming model — controller GET sample**:

  ```csharp
  // Program.cs
  builder.Services.AddLazyCache(); // adds IAppCache singleton

  [ApiController]
  [Route("api/[controller]")]
  public sealed class ConcertController : ControllerBase
  {
      private readonly IAppCache _cache;
      private readonly IConcertRepository _repo;
      public ConcertController(IAppCache cache, IConcertRepository repo)
          => (_cache, _repo) = (cache, repo);

      [HttpGet("{id:int}")]
      public Task<Concert?> GetConcert(int id) =>
          _cache.GetOrAddAsync(
              $"concert:{id}",
              entry =>
              {
                  entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
                  return _repo.GetConcertAsync(id, CancellationToken.None);
              });
  }
  ```

- **Stampede protection**: **Yes** — "Guaranteed single evaluation of your factory delegate" via `Lazy<T>` ([LazyCache README](https://github.com/alastairtree/LazyCache)).
- **Invalidation / tagging**: `Remove(key)` only; no tags.
- **Eviction**: Inherited from underlying `MemoryCacheEntryOptions` — sliding/absolute, `SizeLimit`. Default duration 20 min.
- **Distributed support**: **No.** In-process only.
- **Observability**: None beyond `ILogger`.
- **Maintenance / community**: ~1.8k stars, 14 contributors, **no release since Sep 2021** (~4½ years). Author explicitly recommends migrating to `HybridCache`.
- **Pros for Relecloud**: Tiny, drop-in upgrade over `IMemoryCache` if the only missing thing is single-evaluation/stampede protection; mockable `IAppCache` interface fits the Mock-vs-Azure DI pattern.
- **Cons for Relecloud**: Effectively in maintenance mode and superseded by HybridCache per its own author; no L2/distributed story; no tagging; choosing it in 2026 means inheriting a deprecated dependency.

---

## 6. `FusionCache` (ZiggyCreatures.FusionCache)

- **Source / NuGet**: [`ZiggyCreatures/FusionCache`](https://github.com/ZiggyCreatures/FusionCache) — [`ZiggyCreatures.FusionCache` 2.6.0](https://www.nuget.org/packages/ZiggyCreatures.FusionCache) (released **2026-03-14**); 3.7k GitHub stars; 31.6M downloads; MIT; targets `netstandard2.0` + `net8.0`. Used by Microsoft's [Data API Builder](https://devblogs.microsoft.com/azure-sql/data-api-builder-ga/); Google OSS Peer Bonus award (2021).
- **Programming model — controller GET sample**:

  ```csharp
  // Program.cs
  builder.Services.AddFusionCache()
      .WithDefaultEntryOptions(new FusionCacheEntryOptions
      {
          Duration = TimeSpan.FromMinutes(10),
          IsFailSafeEnabled = true,
          FailSafeMaxDuration = TimeSpan.FromHours(2),
          FailSafeThrottleDuration = TimeSpan.FromSeconds(30),
          FactorySoftTimeout = TimeSpan.FromMilliseconds(200),
          FactoryHardTimeout = TimeSpan.FromSeconds(2),
          EagerRefreshThreshold = 0.8f
      })
      .WithSerializer(new FusionCacheSystemTextJsonSerializer())
      .WithDistributedCache(new RedisCache(new RedisCacheOptions
          { Configuration = builder.Configuration.GetConnectionString("Redis") }))
      .WithBackplane(new RedisBackplane(new RedisBackplaneOptions
          { Configuration = builder.Configuration.GetConnectionString("Redis") }));

  [ApiController]
  [Route("api/[controller]")]
  public sealed class ConcertController : ControllerBase
  {
      private readonly IFusionCache _cache;
      private readonly IConcertRepository _repo;
      public ConcertController(IFusionCache cache, IConcertRepository repo)
          => (_cache, _repo) = (cache, repo);

      [HttpGet("{id:int}")]
      public ValueTask<Concert?> GetConcert(int id, CancellationToken ct) =>
          _cache.GetOrSetAsync<Concert?>(
              $"concert:{id}",
              async (ctx, c) => await _repo.GetConcertAsync(id, c),
              tags: new[] { "concerts", $"concert:{id}" },
              token: ct);
  }
  ```

- **Stampede protection**: **Yes** — "automatic protection, both local (single node) and distributed (multiple nodes)" ([FusionCache README — Resiliency](https://github.com/ZiggyCreatures/FusionCache#-features)).
- **Invalidation / tagging**: **Yes** — tags + a `Clear()` operation that works even with shared L2 / cache-key prefix ([FusionCache Tagging docs](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/Tagging.md)).
- **Eviction**: Per-entry `Duration` (overall), `DistributedCacheDuration` (L2 cap), `JitterMaxDuration` (anti-stampede on expiry), soft/hard timeouts, eager refresh, fail-safe (serve stale on factory failure). Backed by `IMemoryCache` for L1.
- **Distributed support**: **First-class L1+L2** via any `IDistributedCache` (Redis, SQL Server, Cosmos, etc.) **plus a backplane** (in-memory for tests, Redis pub/sub for production) that broadcasts invalidations to other nodes' L1. Auto-Recovery handles backplane outages.
- **Observability**: **OpenTelemetry first-class** ([`ZiggyCreatures.FusionCache.OpenTelemetry`](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/OpenTelemetry.md)), structured `ILogger` logging, rich event surface, plus a `Chaos` package for failure-mode testing. Implements Microsoft `HybridCache` API ([Microsoft HybridCache integration docs](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/MicrosoftHybridCache.md)) so `HybridCache` consumers transparently get FusionCache's extras.
- **Maintenance / community**: **Very active** — 62 releases, 46 contributors, 2.6.0 shipped Mar 2026; production use at Microsoft (Data API Builder).
- **Pros for Relecloud**: Best-in-class resilience features that align with the Reliable Web App pattern — fail-safe (serve stale concert listings if SQL momentarily fails), soft/hard timeouts that complement the existing Polly retry+circuit breaker on `HttpClient` in `src/Relecloud.Web.CallCenter/Startup.cs`, eager refresh to mask cold-cache latency, OpenTelemetry into the existing Application Insights + Azure Monitor pipeline (`infra/modules/azure-monitor.bicep`), and a backplane that actually keeps the multi-instance App Service L1 caches in sync — something HybridCache alone doesn't provide. Also supports the `HybridCache` abstraction, so you can keep controller code framework-API-clean.
- **Cons for Relecloud**: More configuration surface than HybridCache; a third-party dependency to vet (mitigated by Microsoft using it). Backplane requires Redis to be useful across instances. If the team plans to standardize strictly on Microsoft-shipped libraries, may be a non-starter.

---

## 7. `EasyCaching`

- **Source / NuGet**: [`dotnetcore/EasyCaching`](https://github.com/dotnetcore/EasyCaching) — [`EasyCaching.Core` 1.9.2](https://www.nuget.org/packages/EasyCaching.Core) (released **2023-10-31**); ~2.1k stars; 47 contributors; MIT; member project of .NET Core Community. Targets `netstandard2.0` + `net6.0`.
- **Programming model — controller GET sample**:

  ```csharp
  // Program.cs
  builder.Services.AddEasyCaching(options =>
  {
      options.UseInMemory("default");
      // optional Redis provider for L2 / hybrid
      options.UseRedis(c =>
      {
          c.DBConfig.Endpoints.Add(new ServerEndPoint("redis", 6379));
      }, "redis1").WithSystemTextJson("redis1");
  });

  [ApiController]
  [Route("api/[controller]")]
  public sealed class ConcertController : ControllerBase
  {
      private readonly IEasyCachingProvider _cache;
      private readonly IConcertRepository _repo;
      public ConcertController(IEasyCachingProviderFactory factory, IConcertRepository repo)
          => (_cache, _repo) = (factory.GetCachingProvider("default"), repo);

      [HttpGet("{id:int}")]
      public async Task<Concert?> GetConcert(int id, CancellationToken ct)
      {
          var entry = await _cache.GetAsync<Concert>(
              $"concert:{id}",
              () => _repo.GetConcertAsync(id, ct)!,
              TimeSpan.FromMinutes(5));
          return entry.Value;
      }
  }
  ```

- **Stampede protection**: **Yes** in the in-memory provider via mutex (`LockMs` / `SleepMs` config in [`InMemoryCachingOptions`](https://github.com/dotnetcore/EasyCaching#step-2--configure-startup-class)).
- **Invalidation / tagging**: Key prefix removal (`RemoveByPrefixAsync`); no first-class tag system across providers.
- **Eviction**: Per-entry expiration; `SizeLimit`, `MaxRdSecond` (random jitter), `ExpirationScanFrequency`.
- **Distributed support**: **Provider-based abstraction** — InMemory, Redis (`StackExchange`/`CSRedis`/`FreeRedis`), Memcached, SQLite, FasterKv, Disk, LiteDB; plus a `HybridCache` provider that combines a local + distributed provider with a `Bus` (Redis/RabbitMQ/Kafka/Zookeeper) for sync ([EasyCaching README — Nuget Packages](https://github.com/dotnetcore/EasyCaching#nuget-packages)).
- **Observability**: Optional logging flag (`EnableLogging`); no native OpenTelemetry. Has AOP interceptors (`EasyCaching.Interceptor.Castle` / `AspectCore`) that decorate methods with cache attributes.
- **Maintenance / community**: ~2.1k stars, but **no stable release since v1.9.2 in Oct 2023** (~2½ years). Last commits ~2 years ago per repo activity.
- **Pros for Relecloud**: Strong provider abstraction maps cleanly onto the existing Mock-vs-Azure DI pattern (swap providers via config); attribute/interceptor model nice for cross-cutting cache concerns; multiple bus options if Redis isn't the chosen backplane.
- **Cons for Relecloud**: Slowing release cadence (last release pre-dates HybridCache GA); no tagging; observability is weak vs. FusionCache; requires `netstandard2.0`-style code and adds non-Microsoft transitive dependencies; AOP interceptors add runtime complexity.

---

## 8. `CacheManager` (historical note + correction)

- **Source / NuGet**: [`MichaCo/CacheManager`](https://github.com/MichaCo/CacheManager) — [`CacheManager.Core` 3.0.0](https://www.nuget.org/packages/CacheManager.Core) (released **2026-02-18**, prior 2.0 in 2024). Apache-2.0; ~2.4k GitHub stars; targets `netstandard2.0` + `net8.0` + `net472`. **Correction to brief**: not unmaintained — but did go through a long quiet period (~2018–2023). 2.0 dropped Memcached, Couchbase, Web, and PerformanceCounters.
- **Programming model — controller GET sample**:

  ```csharp
  builder.Services.AddSingleton(_ =>
      CacheFactory.Build<Concert>("concertCache", settings => settings
          .WithMicrosoftMemoryCacheHandle()
              .WithExpiration(ExpirationMode.Absolute, TimeSpan.FromMinutes(5))));

  [ApiController]
  [Route("api/[controller]")]
  public sealed class ConcertController : ControllerBase
  {
      private readonly ICacheManager<Concert> _cache;
      private readonly IConcertRepository _repo;
      public ConcertController(ICacheManager<Concert> cache, IConcertRepository repo)
          => (_cache, _repo) = (cache, repo);

      [HttpGet("{id:int}")]
      public Concert? GetConcert(int id)
          => _cache.GetOrAdd($"concert:{id}",
              _ => _repo.GetConcertAsync(id, CancellationToken.None).GetAwaiter().GetResult());
  }
  ```

- **Stampede protection**: No first-class single-flight; `GetOrAdd` is not guaranteed single-execution across threads ([feature list](https://github.com/MichaCo/CacheManager#list-of-features)).
- **Invalidation / tagging**: `Region`s — group keys and remove all by region.
- **Eviction**: Sliding/absolute per handle or per item; events on eviction.
- **Distributed support**: Via `CacheManager.StackExchange.Redis`; multi-handle layered cache (memory in front of Redis); cache synchronization via Redis pub/sub backplane.
- **Observability**: Logging via `Microsoft.Extensions.Logging`; rich event system (`OnGet`, `OnAdd`, `OnPut`, `OnRemove`, `OnClear`, `OnRemoveByHandle`); PerformanceCounters dropped in 2.0.
- **Maintenance / community**: ~2.4k stars, 12 contributors, 27 releases, low velocity.
- **Pros for Relecloud**: Mature layered-cache concept with backplane predates HybridCache by years; regions cover the "tag" use case adequately; not poorly designed.
- **Cons for Relecloud**: No real stampede protection; sync-first API surface; lower ergonomic fit than HybridCache/FusionCache for an async ASP.NET Core 8 codebase; Apache-2.0 is fine but the historical quiet period is a real risk signal compared to Microsoft (HybridCache) or weekly-active FusionCache. **Mention only as a historical option** per brief.

---

## Comparison matrix

| Option | Type | Stampede | Tagging | L2 (Distributed) | Telemetry | Programming model | Verdict-fit for Relecloud |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `IMemoryCache` | Object cache (L1) | No | No (only `Remove(key)`) | No | `ILogger` only | `GetOrCreateAsync(key, factory)` | OK as a baseline; missing stampede + multi-instance story |
| Response Caching + `[ResponseCache]` | HTTP cache headers | No | No | n/a (delegated to Front Door / browser) | `ILogger` only | `[ResponseCache(Duration=…, VaryByQueryKeys=…)]` | Complementary CDN-hint layer only; useless for authenticated pages |
| Output Caching + `[OutputCache]` | Server-side response cache | Yes (resource locking) | Yes (`Tag` + `EvictByTagAsync`) | Yes via dedicated Redis store package | `ILogger` only | `[OutputCache(PolicyName=…, Tags=…)]` | Strong fit when caching whole controller GETs; per-instance L1 unless Redis added |
| `HybridCache` | Object cache (L1+L2) | Yes | Yes (`RemoveByTagAsync`) | Yes via any `IDistributedCache` | `ILogger` only | `cache.GetOrCreateAsync(key, factory, tags)` | Excellent default; needs Redis L2 to keep multi-instance L1 in sync |
| `LazyCache` | Object cache (L1) | Yes (`Lazy<T>`) | No | No | `ILogger` only | `cache.GetOrAddAsync(key, factory)` | Deprecated by author in favor of HybridCache; avoid for new code |
| `FusionCache` | Object cache (L1+L2 + backplane) | Yes (local + distributed) | Yes | Yes via any `IDistributedCache` + Redis backplane | OpenTelemetry, structured logs, events | `cache.GetOrSetAsync(key, factory, tags)` | Best resilience + observability; superset of HybridCache |
| `EasyCaching` | Provider-abstracted cache (L1/L2/Hybrid) | Yes (in-memory mutex) | No (prefix-only) | Yes via providers + Bus | `ILogger` flag only | `provider.GetAsync(key, factory, ttl)` | Slowing maintenance; weak telemetry; not the strongest pick |
| `CacheManager` | Layered cache abstraction | No | Yes (regions) | Yes via Redis handle + pub/sub | `ILogger` + events | `cacheManager.GetOrAdd(key, factory)` | Mature but lower velocity and missing stampede; mention only |

---

## Top 3 candidates for this codebase (no final winner picked)

1. **`HybridCache`** — Microsoft-shipped, GA, drop-in `GetOrCreateAsync` with built-in stampede protection and tag invalidation; minimum-surprise choice that aligns with the codebase's existing Microsoft.Extensions.* idiom and trivially adds Azure Cache for Redis as L2 later.
2. **`FusionCache`** — Same `HybridCache`-shaped API plus fail-safe, soft/hard timeouts, eager refresh, OpenTelemetry, and a real cross-instance backplane — the resilience features map 1:1 onto the Reliable Web App pattern's goals and the existing Polly + Application Insights stack.
3. **ASP.NET Core Output Caching** — When the unit of caching is a whole controller GET response (catalog listings, concert detail JSON for anonymous users), the built-in middleware gives stampede protection, tag eviction, ETag revalidation, and a clean Redis upgrade path with zero changes to controller logic.

---

## Recommended next research (not completed)

- [ ] Concrete benchmark numbers (latency, allocations, throughput) for HybridCache vs FusionCache vs LazyCache on .NET 8 — see [FusionCache Comparison doc](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/Comparison.md) for a starting point.
- [ ] Verify Azure Cache for Redis pricing tier vs. expected catalog QPS and cache size budget for an L2 strategy.
- [ ] Check whether existing `MockConcertSearchService` / `MockTicketRepository` in `src/Relecloud.Web.CallCenter/Services/MockServices` are the natural decoration point for a `Cached*` decorator vs. caching inside the API project.
- [ ] Confirm Front Door + `Cache-Control` interaction so Output/Response Caching choices don't double-cache or fight Front Door rules.

## Clarifying questions for the parent

1. Should the cache live in **`Relecloud.Web.CallCenter` (MVC frontend)** to short-circuit `HttpClient` calls to the API, in **`Relecloud.Web.CallCenter.Api`** to short-circuit DB/search-index calls, or both layers?
2. Is **Azure Cache for Redis** acceptable as new infrastructure in `infra/main.bicep`, or must the choice work with in-process L1 only (which excludes any cross-instance invalidation)?
3. Hard requirement on **Microsoft-shipped only** dependencies, or are MIT-licensed community libraries (FusionCache, EasyCaching) acceptable?
4. Required telemetry depth — is **Application Insights via `ILogger` + dependency tracking** sufficient, or is **OpenTelemetry traces/metrics** for cache hit/miss/stampede a hard requirement?
