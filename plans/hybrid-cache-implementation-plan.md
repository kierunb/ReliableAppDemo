# Hybrid Cache Implementation Plan for API GET Endpoints

## Objective
Implement in-memory caching using Hybrid Cache in all API controller GET methods and invalidate related cache entries on write operations.

## Scope
- Project: `src/Relecloud.Web.CallCenter.Api`
- Controllers:
  - `ConcertController`
  - `ImageController`
  - `SearchController` (GET suggestion endpoint)
  - `TicketController`
  - `UserController`

## Implementation Steps
1. Add `Microsoft.Extensions.Caching.Hybrid` package reference.
2. Register Hybrid Cache in `Startup.ConfigureServices` with default expiration settings.
3. Introduce centralized cache keys and cache tags in `Infrastructure/CacheKeys.cs`.
4. Remove legacy `IDistributedCache` cache-aside logic from `SqlDatabaseConcertRepository`.
5. Apply `HybridCache.GetOrCreateAsync` to each GET endpoint in the controllers listed above.
6. Add tag-based invalidation on relevant write operations:
   - `ConcertController`: create/update/delete invalidates `concerts` tag.
   - `TicketController`: purchase invalidates `tickets` tag.
   - `UserController`: create/update invalidates `users` tag.
7. Build solution projects to verify successful compilation.

## Key Decisions
- Keep existing endpoint contracts, including `IAsyncEnumerable` methods in `ConcertController`.
- Cache ticket images as `byte[]` in `ImageController`.
- Move caching responsibility to controllers for GET operations.

## Validation
- Build API project: `dotnet build src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj`
- Build frontend project: `dotnet build src/Relecloud.Web.CallCenter/Relecloud.Web.CallCenter.csproj`
