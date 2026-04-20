<!-- markdownlint-disable-file -->

# Codebase Controllers Survey — In-Memory Caching of GET Endpoints

## Outline

- Goal: gather facts to add in-memory caching to all GET-style controller actions in `Relecloud.Web.CallCenter` (MVC frontend) and `Relecloud.Web.CallCenter.Api` (Web API backend).
- Scope: controller inventory, current caching state, DI / middleware wiring, read-vs-write service surface, models for cache key design, tests, app settings, and Redis presence in infra.
- Two projects, two layers: the MVC frontend talks to the API backend via `HttpClient` + Polly; the API backend talks to SQL/Search/Blob.

## Research Executed

### File Analysis — Frontend Controllers (`src/Relecloud.Web.CallCenter/Controllers/`)

**`src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs`** — `class ConcertController : Controller` (no `[Authorize]` at class level)

- `Index()` — lines 34–46. MVC convention GET. Returns `View(IConcollection<Concert>)` from `concertService.GetUpcomingConcertsAsync(10)`. **Shared, anonymous-safe.**
- `Create()` — lines 51–57. `[HttpGet] [Authorize(Roles.Administrator)]`. Returns empty form view. **Stateless, no cache value.**
- `Edit(int id)` — lines 99–114. `[HttpGet] [Authorize(Roles.Administrator)]`. Loads `Concert` for editing. **Admin-only, fresh data preferred.**
- `Delete(int id)` — lines 152–164. `[HttpGet] [Authorize(Roles.Administrator)]`. Confirmation view. **Admin-only.**
- `Details(int id)` — lines 196–217. MVC convention GET. Returns `View(Concert)` via `GetConcertByIdAsync(id)`; redirects non-admins if `!IsVisible`. **Shared but visibility-filtered (cache key should not depend on user, only on id; visibility check happens after fetch).**
- `Search(SearchRequest request)` — lines 223–240. MVC convention GET (binds query string). Uses `concertSearchService.SearchAsync`. **Shared per-query.**
- `Suggest(string query)` — lines 246–258. MVC convention GET, returns `JsonResult`. **Shared per-query.**
- No `[ResponseCache]`, `[OutputCache]`, or manual caching.

**`src/Relecloud.Web.CallCenter/Controllers/CartController.cs`** — `class CartController : Controller`

- `Index()` — lines 39–50. MVC convention GET. Builds `CartViewModel` from `HttpContext.Session` data + `concertService.GetConcertsByIdAsync(...)`. **User/session-specific (session cart). DO NOT cache the view; the underlying concert lookups could share cache.**
- `Add(int concertId)` — lines 56–64. MVC convention GET (confirmation page). Loads concert by id. **Shared concert data, but trivial UI.**
- All `[HttpPost]` actions (`Add`, `Remove`, `Checkout`, `CheckoutConfirmed`) and `Checkout()` (`[Authorize]` GET, lines 121–129) are **mutating or user-specific** — no caching.

**`src/Relecloud.Web.CallCenter/Controllers/HomeController.cs`** — `class HomeController : Controller`

- `Index()` — lines 13–16. Static view. **No data, caching not useful.**
- `Error(string message)` — lines 18–22. **Error path, no cache.**

**`src/Relecloud.Web.CallCenter/Controllers/ImageController.cs`** — `class ImageController : ControllerBase`, `[Route("webapi/[controller]")] [ApiController]`

- `GetTicketImage(string imageName)` — lines 22–35. `[HttpGet("{imageName}")] [Authorize]`. Streams a blob. **Authenticated, but image bytes for a given `imageName` are shared (immutable artifact). Caching the byte stream in memory has size implications — recommend skipping or using small TTL.**

**`src/Relecloud.Web.CallCenter/Controllers/TicketController.cs`** — `[Authorize] class TicketController : Controller`

- `Index(int currentPage)` — lines 30–49. MVC convention GET. Calls `GetAllTicketsAsync(userId, ...)` where `userId = User.GetUniqueId()`. **Strictly user-specific** — cache key MUST include user id; invalidate on purchase.

### File Analysis — API Controllers (`src/Relecloud.Web.CallCenter.Api/Controllers/`)

**`src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs`** — `[Route("api/[controller]")] [ApiController] class ConcertController : ControllerBase`

- `GetAsync(int id)` — lines 31–50. `[HttpGet("{id}", Name = "GetConcertById")]`. Returns `Concert`; mutates `concert.NumberOfTicketsForSale = await CountAvailableTicketsAsync(...)` — **availability count is volatile**, so cache ttl must be short OR cache only the static portion.
- `GetUpcomingConcertsAsync(int numberOfConcerts = 10)` — lines 187–195. `[HttpGet("GetUpcomingConcerts/{numberOfConcerts?}")]`, returns `IAsyncEnumerable<Concert>`. **Shared. Already cached at the repository layer via `IDistributedCache` + key `CacheKeys.UpcomingConcerts` (1h TTL) — see `SqlDatabaseConcertRepository.GetUpcomingConcertsAsync` (`src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs` lines 65–89).** Note: caching `IAsyncEnumerable` at the controller layer is awkward — better to cache returned collection.
- `GetConcertsByIdAsync(string listOfIds)` — lines 199–217. `[HttpGet("GetConcertsByIds")]`. **Shared. Cache key derived from sorted id list.**
- POST/PUT/DELETE actions are mutating (`CreateAsync` 56–90, `UpdateAsync` 95–144, `DeleteAsync` 149–183) — must invalidate concert caches.
- No `[ResponseCache]`/`[OutputCache]`.

**`src/Relecloud.Web.CallCenter.Api/Controllers/TicketController.cs`** — `[Route("api/[controller]")] [ApiController] class TicketController : ControllerBase`

- `GetAsync(int id)` — lines 35–55. `[HttpGet("{id}")] [Authorize]`. Single ticket. **User-owned but addressed by ticket id; cache should be short-lived.**
- `GetAllTicketsAsync(string userId, int skip, int take = 5)` — lines 60–73. `[HttpGet("ForUser/{userId}")] [Authorize]`. **User-specific** — key must include `userId, skip, take`; invalidate on `PurchaseTicketsAsync`.
- `PurchaseTicketsAsync` — lines 80–161. `[HttpPost("Purchase")] [Authorize]`. Mutating — must invalidate per-user ticket cache and concert availability.

**`src/Relecloud.Web.CallCenter.Api/Controllers/SearchController.cs`** — `[Route("api/[controller]")] [ApiController] class SearchController : ControllerBase`

- `SearchConcertsAsync([FromBody] SearchRequest)` — lines 24–37. `[HttpPost("Concerts")]`. **Note this is POST, not GET** (likely to allow body for filters), but functionally read-only and a strong cache candidate keyed by `SearchRequest` content hash. Out of strict "GET methods" scope unless treated as logical-read.
- `SuggestConcertsAsync(string query)` — lines 41–53. `[HttpGet("SuggestConcerts")]`. **Shared per-query. Ideal cache target with short TTL.**

**`src/Relecloud.Web.CallCenter.Api/Controllers/UserController.cs`** — `[Route("api/[controller]")] [ApiController] class UserController : ControllerBase`

- `GetAsync(string id)` — lines 19–40. `[HttpGet("{id}")]`. **Per-user**, low volatility (display name); cache key includes user id; invalidate on `CreateOrUpdateUserAsync` (PATCH, lines 47–66).

**`src/Relecloud.Web.CallCenter.Api/Controllers/ImageController.cs`** — `[Route("api/[controller]")] [ApiController] class ImageController : ControllerBase` (namespace `Relecloud.Web.Controllers`)

- `GetTicketImage(string imageName)` — lines 24–43. `[HttpGet("{imageName}")] [Authorize]`. Streams blob. **Same caveat as frontend — bytes are immutable per name; in-memory caching binary blobs is risky for memory pressure.**

### File Analysis — Startup / DI Wiring

**`src/Relecloud.Web.CallCenter/Startup.cs`** (frontend)

- `ConfigureServices` lines 38–60: `AddHttpContextAccessor`, `Configure<RelecloudApiOptions>`, `AddControllersWithViews`, `AddApplicationInsightsTelemetry`, then domain service helpers, then `AddAzureCacheForRedis`, `AddHealthChecks`, `AddSession`.
- `AddAzureCacheForRedis` lines 62–74: if `App:RedisCache:ConnectionString` set, calls `services.AddAzureStackExchangeRedisCache(...)` (registers `IDistributedCache`); else `services.AddDistributedMemoryCache()`. **No `AddMemoryCache`, no `AddResponseCaching`, no `AddOutputCache`, no `AddHybridCache`.**
- `AddTicketPurchaseService` 76–94, `AddConcertSearchService` 96–114, `AddTicketImageService` 116–134, `AddConcertContextService` 158–175: same conditional Mock-vs-real pattern. Each registers `HttpClient` with Polly retry+circuit breaker via `AddPolicyHandler(GetRetryPolicy())` / `AddPolicyHandler(GetCircuitBreakerPolicy())`.
- Polly: `GetRetryPolicy` lines 136–143 (DecorrelatedJitterBackoffV2, 3 retries, 500ms base); `GetCircuitBreakerPolicy` lines 145–151 (handles transient + treats 404 as failure, breaks after 5 consecutive for 30s).
- Middleware order in `Configure` lines 261–298: `UseExceptionHandler` (prod) / `UseHsts` → `UseForwardedHeaders` → `UseHttpsRedirection` → `UseStaticFiles` → `UseRouting` → `UseAuthentication` → `UseAuthorization` → `UseSession` → `MapHealthChecks("/healthz")` → `MapControllerRoute(...)`. **No response/output caching middleware in pipeline.**

**`src/Relecloud.Web.CallCenter/Program.cs`** lines 1–66

- Loads Azure App Configuration (`App:AppConfig:Uri`) with managed-identity Key Vault reference, then user secrets, then constructs `Startup`. No caching wiring.

**`src/Relecloud.Web.CallCenter.Api/Startup.cs`** (API)

- `ConfigureServices` lines 33–62: `AddMicrosoftEntraIdServices` → `AddControllers` → `AddAzureAppConfiguration` → `AddEndpointsApiExplorer` + `AddSwaggerGen` → `AddApplicationInsightsTelemetry` → `AddAzureSearchService` → `AddConcertContextServices` → `AddDistributedSession` → `AddPaymentGatewayService` → `AddTicketManagementService` → `AddTicketImageService` → `AddScoped<ApplicationInitializer>` → `AddHealthChecks`. **No `AddMemoryCache`, `AddResponseCaching`, `AddOutputCache`, `AddHybridCache`.**
- `AddDistributedSession` lines 130–143 — same Redis-or-in-memory `IDistributedCache` pattern.
- `AddConcertContextServices` lines 105–125: registers `ConcertDataContext` (`AddDbContextPool` with `EnableRetryOnFailure(5, 3s, null)`) and `IConcertRepository → SqlDatabaseConcertRepository`, OR `MockConcertRepository` if no SQL connection string.
- `AddAzureSearchService` lines 86–103: 3-way (Mock / SQL search / Azure Search).
- `AddTicketImageService` lines 152–161: singleton `BlobServiceClient` (Azure SDK best practice).
- `Configure` lines 163–199: `UseAzureAppConfiguration` → swagger (dev) → `ApplicationInitializer.Initialize()` → exception handler/HSTS → `UseIntermittentErrorRequestMiddleware` (chaos) → `UseHttpsRedirection` → `UseAuthentication` → `UseAuthorization` → `MapHealthChecks` → `MapGet("/")` → `MapControllers`. **No caching middleware.**

### File Analysis — Service Interfaces

**`src/Relecloud.Web.Models/Services/IConcertContextService.cs`** lines 1–20

```csharp
Task<CreateResult> CreateConcertAsync(Concert newConcert);   // mutating → invalidate concert + upcoming
Task<UpdateResult> UpdateConcertAsync(Concert model);        // mutating
Task<DeleteResult> DeleteConcertAsync(int id);               // mutating
Task<Concert?> GetConcertByIdAsync(int id);                  // read, shared
Task<ICollection<Concert>> GetConcertsByIdAsync(ICollection<int> ids); // read, shared
Task<ICollection<Concert>> GetUpcomingConcertsAsync(int count);        // read, shared
Task<Ticket?> GetTicketByIdAsync(int id);                    // read, per-user data
Task<PagedResult<Ticket>> GetAllTicketsAsync(string userId, int skip, int take); // user-specific
Task<UpdateResult> CreateOrUpdateUserAsync(User user);       // mutating
Task<User?> GetUserByIdAsync(string id);                     // read, per-user
```

**`src/Relecloud.Web.Models/Services/IConcertSearchService.cs`** lines 1–10

```csharp
Task<SearchResponse<ConcertSearchResult>> SearchAsync(SearchRequest request);  // read
Task<ICollection<string>> SuggestAsync(string query);                          // read
```

**`src/Relecloud.Web.CallCenter.Api/Services/IConcertRepository.cs`** lines 1–11

- Inherits `IConcertContextService` and adds `Initialize()`, `CreateCustomerAsync`, `GetCustomerByEmailAsync`.

**`src/Relecloud.Web.CallCenter/Services/RelecloudApiServices/RelecloudApiConcertService.cs`** — frontend `IConcertContextService` impl. Each method calls `PrepareAuthenticatedClient()` then `httpClient.SendAsync(...)`. GET methods all return `JsonSerializer.Deserialize<...>` results — these are the natural cache surface in the frontend layer. (Lines 117–169 cover all read methods.)

**`src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs`** lines 1–179

- Already injects `IDistributedCache` and uses `CacheKeys.UpcomingConcerts` only (lines 65–89 read; lines 28, 36, 47 invalidate on Create/Update/Delete).
- `GetConcertByIdAsync` (54–57), `GetConcertsByIdAsync` (59–62), `GetTicketByIdAsync` (130–133), `GetUserByIdAsync` (135–138), `GetCustomerByEmailAsync` (140–149), `GetAllTicketsAsync` (113–120) — **NOT cached** today; read directly via EF `AsNoTracking()`.

**`src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs`** lines 1–8

```csharp
public const string UpcomingConcerts = "UpcomingConcerts";
public const string ConcertIdServiceMap = "ConcertIdServiceMap";
```

Existing key namespace — extend here for new concert/user/ticket/search keys.

### File Analysis — Models (`src/Relecloud.Web.Models/ConcertContext/`)

- `Concert.cs` lines 1–28: `Id` (int), `IsVisible`, `Artist`, `Title`, `Price`, `StartTime`, audit fields, plus volatile `NumberOfTicketsForSale` (calculated, not in DB).
- Other entity files: `Ticket.cs`, `User.cs`, `Customer.cs`, `PagedResult.cs`, `CreateResult.cs`, `UpdateResult.cs`, `DeleteResult.cs`, `TicketNumber.cs`. Naturally keyed by `Id` (int) for Concert/Ticket/Customer, `string` for User. Suggested key shapes:
  - `concert:{id}`, `concerts:upcoming:{count}`, `concerts:byIds:{sortedIdsHash}`
  - `ticket:{id}`, `tickets:user:{userId}:{skip}:{take}`
  - `user:{id}`, `customer:email:{emailLowered}`
  - `search:suggest:{query}`, `search:concerts:{requestHash}` (if treating POST as cacheable)

### File Analysis — Tests (`src/Relecloud.Tests/`)

- Project file `Relecloud.Tests.csproj` lines 1–22: net8.0, xUnit 2.5.3, coverlet, `Microsoft.NET.Test.Sdk` 17.8.0. **No project references** to Web/Api — currently empty test surface (no `.cs` files in directory listing).
- `grep_search` for `MemoryCache|ResponseCache|OutputCache|HybridCache|IDistributedCache` across `src/**` returned only the 4 hits in `Startup.cs` (×2 `AddDistributedMemoryCache`) and `SqlDatabaseConcertRepository.cs` (×2 `IDistributedCache cache`) — **no caching tests exist**.

### File Analysis — appsettings

**`src/Relecloud.Web.CallCenter/appsettings.json`** lines 1–43

- Has `App:RedisCache:ConnectionString` (empty in default) — drives the distributed-cache branch.
- No memory-cache / response-cache / output-cache settings.

**`src/Relecloud.Web.CallCenter.Api/appsettings.json`** lines 1–14

- Minimal; logging + Entra Id placeholders. No cache settings (cache config comes from Azure App Configuration via `App:AppConfig:Uri`).

### Code Search Results — Infrastructure (Redis presence)

`grep_search` for `redis|Redis|RedisCache` in `infra/**` (top hits):

- `infra/modules/application-resources.bicep` lines 376–395: provisions `module redis '../core/database/azure-cache-for-redis.bicep'` with SKU `Standard`/`Basic` based on `isProduction`, family `C`, capacity `1`/`0`, plus private endpoint name `resourceNames.redisPrivateEndpoint`.
- `infra/core/database/azure-cache-for-redis.bicep` and `infra/types/RedisUser.bicep` define the resource and user type.
- **Redis IS provisioned by IaC**, but the in-memory caching task is independent of it. Future evolution: swap from `IMemoryCache` → `HybridCache` (L1 in-memory + L2 Redis via existing `AddAzureStackExchangeRedisCache`).

## Key Discoveries

### Project Structure

- Two-project ASP.NET Core 8 layout: `Relecloud.Web.CallCenter` (MVC, mostly `Controller` base) and `Relecloud.Web.CallCenter.Api` (Web API, all `[ApiController] : ControllerBase`).
- Shared models in `Relecloud.Web.Models`. Service interfaces (`IConcertContextService`, `IConcertSearchService`) live in `Relecloud.Web.Models/Services/` and are reused on both sides.
- Conditional Mock-vs-real DI registrations everywhere (controlled by config keys like `App:RelecloudApi:BaseUri`, `App:SqlDatabase:ConnectionString`, `App:AzureSearch:ServiceName`, `App:RedisCache:ConnectionString`).

### Implementation Patterns

- **Polly is wired only on the frontend → API HttpClients** (retry with decorrelated jitter, circuit breaker treating 404 as failure). API → SQL uses EF Core `EnableRetryOnFailure(5, 3s)` instead.
- **Existing caching is partial and lives in the API repository, not in controllers**: `SqlDatabaseConcertRepository.GetUpcomingConcertsAsync` caches via `IDistributedCache` keyed by `CacheKeys.UpcomingConcerts`, 1h TTL, invalidated by Create/Update/Delete (`SqlDatabaseConcertRepository.cs:28,36,47,65-89`).
- **`IDistributedCache` is registered in BOTH projects** (Redis when configured, else in-memory via `AddDistributedMemoryCache`). `IMemoryCache` is **not explicitly registered** anywhere — `AddControllersWithViews`/`AddControllers` does NOT register `IMemoryCache`; an explicit `services.AddMemoryCache()` call is required in both `Startup.cs` files before using `IMemoryCache` (Microsoft docs: services that depend on `IMemoryCache` will fail without it).
- **No response-caching, output-caching, or hybrid-cache services or middleware** are configured. Adding `[ResponseCache]` attributes today has no effect because `services.AddResponseCaching()` + `app.UseResponseCaching()` are absent.
- **GET surface is mixed**: shared (concerts list, concert by id, search/suggest), user-specific (tickets list, user profile, cart view), admin-only (edit/delete confirmations), and binary (image streaming). Cache strategy must vary by category.
- **Volatile field warning**: `Concert.NumberOfTicketsForSale` is recomputed in `ConcertController.GetAsync` (api) at every request via `ticketService.CountAvailableTicketsAsync`. Caching the full `Concert` for long periods will serve stale availability counts — either short TTL or cache only the static portion.
- **Cache invalidation hooks must hit existing key `CacheKeys.UpcomingConcerts` plus any new keys**: write paths to instrument are `ConcertController.CreateAsync/UpdateAsync/DeleteAsync` (api), `TicketController.PurchaseTicketsAsync` (api), `UserController.CreateOrUpdateUserAsync` (api), and the corresponding frontend POSTs that call them.
- **Search endpoint on the API is `[HttpPost]`** (`SearchController.SearchConcertsAsync`), not GET. Strict "GET methods" scope excludes it; the analogous frontend `ConcertController.Search` is a GET (query-string bound).
- **`IAsyncEnumerable<Concert>` return shape** in `ConcertController.GetUpcomingConcertsAsync`/`GetConcertsByIdAsync` (api) requires materializing to `IReadOnlyList<Concert>` for in-memory caching.
- **No existing tests** exist in `Relecloud.Tests` (project compiles but contains no `.cs` files referencing controllers/services); a caching test scaffold can be created from scratch.

## Complete Examples

### Existing distributed-cache pattern to mirror with `IMemoryCache`

`src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs` lines 65–89:

```csharp
public async Task<ICollection<Concert>> GetUpcomingConcertsAsync(int count)
{
    IList<Concert>? concerts;
    var concertsJson = await this.cache.GetStringAsync(CacheKeys.UpcomingConcerts);
    if (concertsJson != null)
    {
        concerts = JsonSerializer.Deserialize<IList<Concert>>(concertsJson);
    }
    else
    {
        concerts = await this.database.Concerts.AsNoTracking()
            .Where(c => c.StartTime > DateTimeOffset.UtcNow && c.IsVisible)
            .OrderBy(c => c.StartTime)
            .Take(count)
            .ToListAsync();
        concertsJson = JsonSerializer.Serialize(concerts);
        var cacheOptions = new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1)
        };
        await this.cache.SetStringAsync(CacheKeys.UpcomingConcerts, concertsJson, cacheOptions);
    }
    return concerts ?? new List<Concert>();
}
```

### Existing invalidation pattern

`SqlDatabaseConcertRepository.cs` lines 24–51 — every mutating method ends with `this.cache.Remove(CacheKeys.UpcomingConcerts);`. Same pattern should apply to any new in-memory keys.

### DI hook point for `AddMemoryCache`

In both `src/Relecloud.Web.CallCenter/Startup.cs` (around line 50, before/after `AddAzureCacheForRedis`) and `src/Relecloud.Web.CallCenter.Api/Startup.cs` (around line 60, before `AddHealthChecks`), insert:

```csharp
services.AddMemoryCache();
```

Optional supplements (NOT currently present, ask user):

```csharp
services.AddResponseCaching();      // pairs with [ResponseCache] + app.UseResponseCaching();
services.AddOutputCache();          // ASP.NET Core 7+ output cache, pairs with [OutputCache] + app.UseOutputCache();
```

## Recommended Next Research (not completed)

- [ ] Verify whether the team wants caching at the **controller layer** (per-action, e.g. an action filter or `IMemoryCache` lookup in each action) vs. the **service layer** (mirror the existing repository pattern). The user's wording "in-memory caching to ALL controller GET methods" suggests controller layer — confirm.
- [ ] Decide TTLs per category (upcoming concerts, single concert, user profile, tickets list, search suggestions, image bytes).
- [ ] Decide whether `Concert.NumberOfTicketsForSale` recomputation should bypass the cache or be excluded from cached payload.
- [ ] Confirm whether to also add `services.AddResponseCaching()` / `services.AddOutputCache()` middleware (different mechanism, browser-visible `Cache-Control` vs. server-side memory).
- [ ] Confirm scope on the `SearchController.SearchConcertsAsync` POST — include as logical-read or skip per strict "GET" wording.

## Clarifying Questions

1. Should caching be added at the **controller action level** (memory cache in each action method) or at the **service interface implementation level** (e.g. a decorator for `IConcertContextService` / `IConcertRepository`)? The latter is more reusable and matches the existing `SqlDatabaseConcertRepository` precedent.
2. Should **user-specific GETs** (`TicketController.Index`, api `TicketController.GetAllTicketsAsync`, `UserController.GetAsync`, `ImageController.GetTicketImage`) be cached at all? In-memory cache + multi-instance App Service = inconsistent reads per user.
3. What TTLs are acceptable per category, and is per-action invalidation on the corresponding write endpoints required?
4. Include the `[ApiController] [HttpPost("Concerts")]` search endpoint (logical-read) or strictly exclude POST-shaped reads?
5. Should the existing `IDistributedCache` usage in `SqlDatabaseConcertRepository.GetUpcomingConcertsAsync` be migrated to `IMemoryCache`/`HybridCache`, or kept alongside the new in-memory layer?
