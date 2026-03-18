# Internal Contracts: HybridCache Integration

**Scope**: Internal — no external API contracts change. HTTP endpoints, request/response shapes, and status codes remain identical (FR-010).

## Contract: IConcertRepository cache behavior

The `IConcertRepository` interface is unchanged. Caching is an implementation detail of `SqlDatabaseConcertRepository`. Callers (controllers) are unaware of caching.

### Read methods — cached via HybridCache.GetOrCreateAsync

| Method | Cache key | Tags | TTL | Notes |
|--------|-----------|------|-----|-------|
| `GetUpcomingConcertsAsync(int count)` | `concert:upcoming:{count}` | `["concert"]` | 1 hour | Replaces existing IDistributedCache logic |
| `GetConcertByIdAsync(int id)` | `concert:id:{id}` | `["concert"]` | 10 min | New caching |
| `GetConcertsByIdAsync(ICollection<int> ids)` | `concert:ids:{sorted-ids}` | `["concert"]` | 10 min | New caching |
| `GetTicketByIdAsync(int id)` | `ticket:id:{id}` | `["ticket"]` | 10 min | New caching |
| `GetAllTicketsAsync(string userId, int skip, int take)` | `ticket:user:{userId}:{skip}:{take}` | `["ticket"]` | 10 min | New caching |
| `GetCountForAllTicketsAsync(string userId)` | `ticket:count:{userId}` | `["ticket"]` | 10 min | New caching |
| `GetUserByIdAsync(string id)` | `user:id:{id}` | `["user"]` | 10 min | New caching |

### Write methods — invalidate via HybridCache.RemoveByTagAsync

| Method | Tags invalidated |
|--------|-----------------|
| `CreateConcertAsync(Concert)` | `"concert"`, `"search-suggestion"` |
| `UpdateConcertAsync(Concert)` | `"concert"`, `"search-suggestion"` |
| `DeleteConcertAsync(int)` | `"concert"`, `"search-suggestion"` |
| `CreateOrUpdateUserAsync(User)` | `"user"` |
| `TicketManagementService.ReserveTicketsAsync(int, string, int, int)` | `"ticket"` |

## Contract: SearchController suggestion caching

Suggestions are cached at the controller level because the `IConcertSearchService` has multiple implementations.

| Method | Cache key | Tags | TTL |
|--------|-----------|------|-----|
| `SuggestConcertsAsync(string query)` | `search:suggest:{normalized-query}` | `["search-suggestion"]` | 5 min |

## Contract: HybridCache DI registration

```
Startup.ConfigureServices:
  services.AddHybridCache(options => {
      MaximumPayloadBytes = 1_048_576,
      MaximumKeyLength = 1024,
      DefaultEntryOptions = {
          Expiration = 10 minutes,
          LocalCacheExpiration = 10 minutes
      }
  });
```

`HybridCache` discovers the existing `IDistributedCache` (Redis or `DistributedMemoryCache`) automatically as its L2 backend. No additional configuration needed.

## Excluded endpoints (not cached)

| Endpoint | Reason |
|----------|--------|
| `ImageController.GetTicketImage` | Binary blob payloads; size would exceed `MaximumPayloadBytes` |
| `SearchController.SearchConcertsAsync` | POST-based; complex request body; low cache-hit rate |
| All write endpoints (POST/PUT/PATCH/DELETE) | Write operations are never cached |
