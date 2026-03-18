---
title: Implement HybridCache for all GET methods in controllers
version: 1.0
date_created: 2026-03-18
last_updated: 2026-03-18
---
# Implementation Plan: HybridCache for All Controller GET Methods

Replace the existing manual `IDistributedCache` usage with the `HybridCache` abstraction (`Microsoft.Extensions.Caching.Hybrid`) and extend caching to all GET endpoints across both API and frontend controllers. HybridCache provides a two-tier (L1 in-memory + L2 distributed) cache with built-in stampede protection, tag-based invalidation, and a simpler `GetOrCreateAsync` API — eliminating the manual serialize/deserialize/check pattern currently used in `SqlDatabaseConcertRepository`.

## Architecture and Design

### Why HybridCache over the current approach

| Aspect | Current (`IDistributedCache`) | Target (`HybridCache`) |
|--------|-------------------------------|------------------------|
| Cache tiers | L2 only (Redis or in-memory fallback) | L1 in-process + L2 distributed automatically |
| API surface | Manual `GetStringAsync`/`SetStringAsync` + JSON serialization | `GetOrCreateAsync` with factory + automatic serialization |
| Stampede protection | None (multiple concurrent misses hit DB) | Built-in — only one caller fetches on miss |
| Invalidation | Per-key `Remove` only | Per-key `RemoveAsync` + tag-based `RemoveByTagAsync` |
| Serialization | Manual `JsonSerializer` calls | Automatic (`System.Text.Json` by default) |

### Where to cache

Caching is applied at the **API layer** (the source of truth). The frontend MVC controllers call the API via HTTP and already benefit from Polly resilience policies; caching at the API avoids double-caching and keeps invalidation simple.

**API controllers — GET methods to cache:**

| Controller | Method | Cache key pattern | Tags | TTL | Notes |
|------------|--------|-------------------|------|-----|-------|
| `ConcertController` | `GetAsync(int id)` | `concert-{id}` | `["concerts"]` | 1h | Invalidate on Create/Update/Delete |
| `ConcertController` | `GetUpcomingConcertsAsync(int n)` | `upcoming-concerts-{n}` | `["concerts"]` | 1h | Replaces existing `IDistributedCache` logic in repo |
| `ConcertController` | `GetConcertsByIdAsync(string listOfIds)` | `concerts-by-ids-{sortedIds}` | `["concerts"]` | 1h | Normalize/sort ids for stable key |
| `TicketController` | `GetAsync(int id)` | `ticket-{id}` | `["tickets"]` | 30min | Invalidate on purchase |
| `TicketController` | `GetAllTicketsAsync(userId, skip, take)` | `tickets-{userId}-{skip}-{take}` | `["tickets", "user-tickets-{userId}"]` | 5min | Short TTL — user-specific, changes on purchase |
| `UserController` | `GetAsync(string id)` | `user-{id}` | `["users"]` | 30min | Invalidate on CreateOrUpdate |
| `SearchController` | `SuggestConcertsAsync(string query)` | `suggest-{query}` | `["search"]` | 15min | Short TTL — suggestions change with index |
| `ImageController` | `GetTicketImage(string imageName)` | — | — | — | **Skip** — streams binary data, not suitable for HybridCache serialization |

**Frontend controllers — NOT cached at controller level:**

The frontend MVC controllers (`ConcertController`, `TicketController`, `CartController`, `HomeController`, `ImageController`) delegate to the API via `HttpClient`. Caching at the API layer is sufficient. Adding HybridCache here would introduce stale data risks with no single invalidation point.

**SearchController POST `SearchConcertsAsync`:**
Skip — POST-based search with complex `SearchRequest` body; result freshness depends on Azure Search index updates. Caching search results with arbitrary query parameters risks stale/inconsistent results and memory bloat.

### Invalidation strategy

Use **tag-based invalidation** via `RemoveByTagAsync`:

| Write operation | Tags to invalidate |
|----------------|-------------------|
| `CreateConcertAsync` | `["concerts"]` |
| `UpdateConcertAsync` | `["concerts"]` |
| `DeleteConcertAsync` | `["concerts"]` |
| `PurchaseTicketsAsync` | `["tickets", "user-tickets-{userId}"]` |
| `CreateOrUpdateUserAsync` | `["users"]` |

This replaces the existing `cache.Remove(CacheKeys.UpcomingConcerts)` calls with broader tag-based invalidation that covers all concert-related cache entries.

## Tasks

### Phase 1: NuGet package & DI registration

- [ ] **1.1** Add `Microsoft.Extensions.Caching.Hybrid` NuGet package (latest stable for .NET 8) to `Relecloud.Web.CallCenter.Api.csproj`
- [ ] **1.2** In `Startup.cs` (API project), register HybridCache in `ConfigureServices`:
  ```csharp
  services.AddHybridCache(options =>
  {
      options.DefaultEntryOptions = new HybridCacheEntryOptions
      {
          Expiration = TimeSpan.FromMinutes(30),
          LocalCacheExpiration = TimeSpan.FromMinutes(5)
      };
  });
  ```
  Place this **after** `AddDistributedSession()` (which registers `IDistributedCache` — the L2 backend that HybridCache will automatically use).

### Phase 2: Migrate `SqlDatabaseConcertRepository` from `IDistributedCache` to `HybridCache`

- [ ] **2.1** Change `SqlDatabaseConcertRepository` constructor to inject `HybridCache` instead of `IDistributedCache`
- [ ] **2.2** Rewrite `GetUpcomingConcertsAsync` to use `_cache.GetOrCreateAsync` with tag `["concerts"]` and 1h expiration, removing manual JSON serialization
- [ ] **2.3** Replace `cache.Remove(CacheKeys.UpcomingConcerts)` in `CreateConcertAsync`, `UpdateConcertAsync`, `DeleteConcertAsync` with `_cache.RemoveByTagAsync(["concerts"])` — this invalidates all concert-related cache entries

### Phase 3: Add HybridCache to API controllers

- [ ] **3.1** **ConcertController** — Inject `HybridCache`. Wrap `GetAsync(int id)` with `GetOrCreateAsync($"concert-{id}", ...)`, tags: `["concerts"]`, 1h expiration. Note: `NumberOfTicketsForSale` is a computed value from `ITicketManagementService` — include it in the cached data (cache the fully hydrated concert object)
- [ ] **3.2** **ConcertController** — Wrap `GetUpcomingConcertsAsync` and `GetConcertsByIdAsync` — these already go through the repository which will be cached (step 2.2), so evaluate whether **controller-level** caching adds value or creates double-caching. Decision: only `GetAsync(int id)` needs controller-level caching (because it adds `NumberOfTicketsForSale`). The other two methods get caching from the repository.
- [ ] **3.3** **TicketController** — Inject `HybridCache`. Wrap `GetAsync(int id)` with `GetOrCreateAsync($"ticket-{id}", ...)`, tags `["tickets"]`, 30min. Wrap `GetAllTicketsAsync` with `GetOrCreateAsync($"tickets-{userId}-{skip}-{take}", ...)`, tags `["tickets", $"user-tickets-{userId}"]`, 5min
- [ ] **3.4** **UserController** — Inject `HybridCache`. Wrap `GetAsync(string id)` with `GetOrCreateAsync($"user-{id}", ...)`, tags `["users"]`, 30min
- [ ] **3.5** **SearchController** — Inject `HybridCache`. Wrap `SuggestConcertsAsync(string query)` with `GetOrCreateAsync($"suggest-{normalizedQuery}", ...)`, tags `["search"]`, 15min. Normalize query to lowercase/trimmed for stable cache keys
- [ ] **3.6** **ImageController** (API) — Skip. Binary stream data should not be cached via HybridCache.

### Phase 4: Cache invalidation in write paths

- [ ] **4.1** **ConcertController.CreateAsync** — After successful create, call `_cache.RemoveByTagAsync("concerts")`
- [ ] **4.2** **ConcertController.UpdateAsync** — After successful update, call `_cache.RemoveByTagAsync("concerts")`
- [ ] **4.3** **ConcertController.DeleteAsync** — After successful delete, call `_cache.RemoveByTagAsync("concerts")`
- [ ] **4.4** **TicketController.PurchaseTicketsAsync** — After successful purchase, call `_cache.RemoveByTagAsync("tickets")` and `_cache.RemoveByTagAsync($"user-tickets-{userId}")`
- [ ] **4.5** **UserController.CreateOrUpdateUserAsync** — After successful update, call `_cache.RemoveByTagAsync("users")` and `_cache.RemoveAsync($"user-{model.Id}")`

### Phase 5: Update `CacheKeys.cs`

- [ ] **5.1** Update `src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs` to define cache key prefixes and tag constants:
  ```csharp
  public static class CacheKeys
  {
      // Key prefixes
      public const string ConcertPrefix = "concert-";
      public const string UpcomingConcertsPrefix = "upcoming-concerts-";
      public const string TicketPrefix = "ticket-";
      public const string UserPrefix = "user-";
      public const string SuggestPrefix = "suggest-";

      // Tags
      public const string ConcertsTag = "concerts";
      public const string TicketsTag = "tickets";
      public const string UsersTag = "users";
      public const string SearchTag = "search";

      public static string UserTicketsTag(string userId) => $"user-tickets-{userId}";
  }
  ```

### Phase 6: Cleanup

- [ ] **6.1** Remove the old manual `IDistributedCache` JSON serialization/deserialization code from `SqlDatabaseConcertRepository`
- [ ] **6.2** Review whether `ConcertIdServiceMap` cache key (currently unused) should be removed from `CacheKeys.cs`
- [ ] **6.3** Frontend project's `CacheKeys.cs` (`Relecloud.Web.CallCenter/Infrastructure/CacheKeys.cs`) — remove if no longer referenced, or keep for session-related purposes

### Phase 7: Testing

- [ ] **7.1** Verify existing unit tests in `Relecloud.Tests` still pass (mock services don't use caching, so they should be unaffected)
- [ ] **7.2** Add unit tests for cached controller methods: verify that `HybridCache.GetOrCreateAsync` is called with correct keys and tags. Use `FakeHybridCache` or mock `HybridCache` (it's an abstract class)
- [ ] **7.3** Verify cache invalidation: test that write operations trigger `RemoveByTagAsync` with correct tags
- [ ] **7.4** Build both projects: `dotnet build src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj` and `dotnet build src/Relecloud.Web.CallCenter/Relecloud.Web.CallCenter.csproj`

## Edge Cases to Handle

1. **Null results** — `GetOrCreateAsync` caches the factory result. If `GetConcertByIdAsync(id)` returns `null` for a non-existent concert, HybridCache will cache `null`. Either:
   - Return a sentinel value and check after cache retrieval, OR
   - Don't cache null results — check the result inside the factory and throw to skip caching (HybridCache doesn't cache on exceptions). **Recommended approach**: fetch without cache when result is null, so the 404 path always goes to the DB.

2. **`IAsyncEnumerable` return types** — `GetUpcomingConcertsAsync` and `GetConcertsByIdAsync` in the API `ConcertController` return `IAsyncEnumerable<Concert>`. HybridCache works with `Task<T>`, not `IAsyncEnumerable`. Options:
   - Change to return `ICollection<Concert>` (breaking API change for streaming clients), OR
   - Cache at the repository level only (already handled by step 2.2), and leave the controller yield-streaming as-is.
   **Recommended**: Keep repository-level caching for these; don't add controller-level caching for `IAsyncEnumerable` endpoints.

3. **`GetConcertsByIdAsync` key stability** — The `listOfIds` parameter is a JSON string like `"[1,3,2]"`. The same set of IDs in different order should hit the same cache. Sort the IDs before building the key: `$"concerts-by-ids-{string.Join("-", ids.OrderBy(x => x))}"`.

4. **User-specific ticket data** — `GetAllTicketsAsync` is user-scoped. Cache keys must include `userId` to prevent data leakage between users. The `userId` comes from the route parameter, not from arbitrary user input — but it should still be validated as a non-empty trusted identifier.

5. **Concurrent cache stampede on startup** — HybridCache handles this natively. When multiple requests hit a cold cache simultaneously, only one factory call runs and the rest wait. This is a major improvement over the current `IDistributedCache` approach.

6. **Redis unavailability** — HybridCache degrades gracefully: if `IDistributedCache` (Redis) is unavailable, L1 in-memory cache still works. This aligns with the existing fallback pattern in `AddDistributedSession`.

7. **Serialization of domain models** — `Concert`, `Ticket`, `User`, `PagedResult<T>` must be serializable via `System.Text.Json`. Verify these models don't have circular references or non-serializable properties. Based on codebase review, they are simple EF Core entities already serialized for API responses — this should work.

## Open Questions

1. **Should the frontend project (`Relecloud.Web.CallCenter`) also get HybridCache?** — The frontend proxies all data through the API via `HttpClient`. Adding HybridCache at the frontend would create a second cache layer with independent invalidation. The current recommendation is API-only caching. If frontend caching is desired later, it should be HTTP-level response caching (e.g., `OutputCache` or response cache headers), not data-level HybridCache.

2. **Package version compatibility** — `Microsoft.Extensions.Caching.Hybrid` requires at least .NET 8. The API project targets `net8.0-windows` and the web project targets `net8.0`, both compatible. However, verify the latest stable version of the package matches vs. preview (as of .NET 8, HybridCache was in preview; it became GA in .NET 9). For .NET 8 projects, the NuGet package `Microsoft.Extensions.Caching.Hybrid` version `9.x` or the backport `8.x` preview may be needed. Check NuGet.org for the correct version.

3. **Should `SearchConcertsAsync` (POST) be cached?** — Currently excluded because POST searches with arbitrary parameters risk stale data and memory bloat. If search performance becomes an issue, consider caching with short TTL and normalized request keys.
