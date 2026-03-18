## Why

The API backend (`Relecloud.Web.CallCenter.Api`) currently relies solely on `IDistributedCache` for caching in the `SqlDatabaseConcertRepository`, with manual serialization/deserialization and cache-aside logic limited to `GetUpcomingConcertsAsync`. Most GET endpoints hit the database on every request with no caching at all. Introducing `HybridCache` at the controller level provides a unified, stampede-safe caching layer across all read operations—reducing database load, lowering latency, and leveraging the built-in two-tier (L1 in-memory + L2 distributed) architecture without manual serialization boilerplate.

## What Changes

- Add the `Microsoft.Extensions.Caching.Hybrid` NuGet package to the API project.
- Register `HybridCache` in the API `Startup.ConfigureServices`.
- Inject `HybridCache` into all API controllers that have GET endpoints: `ConcertController`, `TicketController`, `UserController`, `SearchController`.
- Wrap each GET action's data retrieval in `HybridCache.GetOrCreateAsync`, using descriptive cache keys derived from the endpoint and parameters.
- Apply appropriate cache expiration policies (absolute and sliding) per endpoint based on data volatility.
- Invalidate relevant cache entries in write operations (create, update, delete) that already exist in `ConcertController`.
- Remove or adapt the existing manual `IDistributedCache` caching in `SqlDatabaseConcertRepository.GetUpcomingConcertsAsync` to avoid double-caching.

## Capabilities

### New Capabilities
- `hybrid-cache-api-controllers`: In-memory HybridCache integration for all API controller GET methods, including registration, cache key strategy, expiration policies, and cache invalidation on writes.

### Modified Capabilities

## Impact

- **Code**: `Relecloud.Web.CallCenter.Api` — `Startup.cs`, `ConcertController`, `TicketController`, `UserController`, `SearchController`, and `SqlDatabaseConcertRepository`.
- **Dependencies**: New NuGet package `Microsoft.Extensions.Caching.Hybrid` (requires .NET 9+ APIs backported via the package to .NET 8).
- **APIs**: No breaking changes to API contracts; responses remain identical but may be served from cache.
- **Systems**: The existing Redis distributed cache becomes the L2 backing store for HybridCache; local in-memory serves as L1. No infrastructure changes required.
