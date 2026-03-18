## 1. Project Setup

- [ ] 1.1 Add `Microsoft.Extensions.Caching.Hybrid` NuGet package to `Relecloud.Web.CallCenter.Api.csproj`
- [ ] 1.2 Register `HybridCache` in `Startup.ConfigureServices` by calling `services.AddHybridCache()` with default options

## 2. Remove Legacy Repository-Level Caching

- [ ] 2.1 Remove `IDistributedCache` dependency from `SqlDatabaseConcertRepository` constructor and field
- [ ] 2.2 Simplify `GetUpcomingConcertsAsync` to query the database directly without `IDistributedCache` get/set logic
- [ ] 2.3 Remove `cache.Remove(CacheKeys.UpcomingConcerts)` calls from `CreateConcertAsync`, `UpdateConcertAsync`, and `DeleteConcertAsync` in the repository

## 3. ConcertController — Cache GET Methods

- [ ] 3.1 Inject `HybridCache` into `ConcertController` constructor
- [ ] 3.2 Wrap `GetAsync(int id)` data retrieval in `HybridCache.GetOrCreateAsync` with key `concert-by-id-{id}`, tag `"concert"`, and 5-minute absolute expiration
- [ ] 3.3 Wrap `GetUpcomingConcertsAsync` data retrieval in `HybridCache.GetOrCreateAsync` with key `upcoming-concerts-{count}`, tag `"concert"`, and 1-hour absolute expiration
- [ ] 3.4 Wrap `GetConcertsByIdAsync` data retrieval in `HybridCache.GetOrCreateAsync` with key `concerts-by-ids-{sortedIds}`, tag `"concert"`, and 5-minute absolute expiration

## 4. ConcertController — Cache Invalidation on Writes

- [ ] 4.1 Add `HybridCache.RemoveByTagAsync("concert")` after successful concert creation in `CreateAsync`
- [ ] 4.2 Add `HybridCache.RemoveByTagAsync("concert")` after successful concert update in `UpdateAsync`
- [ ] 4.3 Add `HybridCache.RemoveByTagAsync("concert")` after successful concert deletion in `DeleteAsync`

## 5. TicketController — Cache GET Methods and Invalidation

- [ ] 5.1 Inject `HybridCache` into `TicketController` constructor
- [ ] 5.2 Wrap `GetAsync(int id)` data retrieval in `HybridCache.GetOrCreateAsync` with key `ticket-by-id-{id}`, tag `"ticket"`, and 5-minute absolute expiration
- [ ] 5.3 Wrap `GetAllTicketsAsync` data retrieval in `HybridCache.GetOrCreateAsync` with key `tickets-for-user-{userId}-{skip}-{take}`, tag `"ticket"`, and 2-minute absolute expiration
- [ ] 5.4 Add `HybridCache.RemoveByTagAsync("ticket")` after successful ticket purchase in `PurchaseTicketsAsync`

## 6. UserController — Cache GET Method and Invalidation

- [ ] 6.1 Inject `HybridCache` into `UserController` constructor
- [ ] 6.2 Wrap `GetAsync(string id)` data retrieval in `HybridCache.GetOrCreateAsync` with key `user-by-id-{id}`, tag `"user"`, and 10-minute absolute expiration
- [ ] 6.3 Add `HybridCache.RemoveByTagAsync("user")` after successful user create/update in `CreateOrUpdateUserAsync`

## 7. SearchController — Cache Suggestions

- [ ] 7.1 Inject `HybridCache` into `SearchController` constructor
- [ ] 7.2 Wrap `SuggestConcertsAsync` data retrieval in `HybridCache.GetOrCreateAsync` with key `search-suggestions-{query}`, tag `"search"`, and 5-minute absolute expiration

## 8. Verification

- [ ] 8.1 Build the API project and fix any compilation errors
- [ ] 8.2 Run `dotnet test` to ensure existing tests still pass
- [ ] 8.3 Verify the application starts correctly with mock services (no Azure connection strings)
