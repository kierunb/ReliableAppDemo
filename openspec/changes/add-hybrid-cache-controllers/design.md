## Context

The Relecloud API backend (`Relecloud.Web.CallCenter.Api`) serves concert, ticket, user, and search data to the MVC frontend via REST. Currently, the only caching is a manual cache-aside pattern in `SqlDatabaseConcertRepository.GetUpcomingConcertsAsync` using `IDistributedCache` with explicit JSON serialization. All other GET endpoints query the database directly on every request.

The existing infrastructure already provisions Azure Cache for Redis as a distributed cache (configured in `Startup.AddDistributedSession`), and a fallback to in-memory distributed cache exists for local development.

## Goals / Non-Goals

**Goals:**
- Add `HybridCache` to all API controller GET methods to reduce database load and improve response times.
- Use a two-tier caching strategy: L1 in-memory for sub-millisecond reads, L2 distributed (Redis) for cross-instance consistency.
- Eliminate manual serialization boilerplate by leveraging `HybridCache.GetOrCreateAsync`.
- Invalidate cache entries on write operations (create, update, delete) to maintain data freshness.
- Maintain full compatibility with the existing Redis infrastructure and local dev (in-memory) fallback.

**Non-Goals:**
- Caching in the MVC frontend project (`Relecloud.Web.CallCenter`) — that project already uses HttpClient with Polly resilience; frontend caching is out of scope.
- Response caching or output caching at the HTTP layer.
- Changing API contracts, routes, or response shapes.
- Caching for write operations (POST/PUT/DELETE) or the `ImageController` which streams binary blobs.

## Decisions

### 1. Use `HybridCache` over raw `IDistributedCache`

**Decision**: Replace manual `IDistributedCache` usage in the repository and add `HybridCache` at the controller level.

**Rationale**: `HybridCache` provides stampede protection (only one concurrent request populates the cache), automatic serialization, and a built-in L1/L2 tiered model. The manual pattern in `SqlDatabaseConcertRepository` is error-prone and doesn't protect against cache stampedes.

**Alternatives considered**:
- *Keep `IDistributedCache` and extend the pattern*: More boilerplate, no stampede protection, no L1 tier.
- *Use `IMemoryCache` only*: No cross-instance consistency in multi-instance App Service deployments.

### 2. Cache at the controller level, not the repository level

**Decision**: Place `HybridCache.GetOrCreateAsync` calls in the controller GET actions rather than in `IConcertRepository` methods.

**Rationale**: Controllers are the entry point for HTTP requests and know the full request context (route parameters, query strings). This avoids caching at multiple layers and makes cache keys naturally aligned with API endpoints. The existing repository-level cache in `GetUpcomingConcertsAsync` will be removed to prevent double-caching.

**Alternatives considered**:
- *Cache in the repository*: Would require passing cache keys or context down; muddies repository responsibility.
- *Decorator pattern over repository*: Clean but adds complexity disproportionate to the number of methods.

### 3. Cache key strategy

**Decision**: Use the pattern `{EntityType}-{MethodIdentifier}-{Parameters}` — e.g., `concert-by-id-42`, `upcoming-concerts-10`, `user-by-id-abc123`.

**Rationale**: Human-readable, debuggable cache keys that avoid collisions. The entity prefix ensures natural grouping for tag-based invalidation.

### 4. Cache tags for invalidation

**Decision**: Use `HybridCache` tags (e.g., `"concert"`, `"ticket"`, `"user"`) so write operations can invalidate all entries for a given entity type via `RemoveByTagAsync`.

**Rationale**: When a concert is created/updated/deleted, all concert-related cache entries (by-id, upcoming list, by-ids) must be invalidated. Tag-based invalidation is cleaner than tracking individual keys.

### 5. Expiration policies

| Endpoint group | Absolute expiration | Rationale |
|---|---|---|
| Upcoming concerts | 1 hour | Same as existing policy; low volatility |
| Concert by ID | 5 minutes | Moderate access; may change on updates |
| Concerts by IDs | 5 minutes | Cart-related lookups, needs freshness |
| Ticket by ID | 5 minutes | Ticket data rarely changes after creation |
| All tickets for user | 2 minutes | Changes after purchases |
| User by ID | 10 minutes | User profile data changes infrequently |
| Search suggestions | 5 minutes | Search index updates are periodic |

### 6. No caching for `ImageController` and `SearchController.SearchConcertsAsync`

**Decision**: Skip caching for image blob streaming and full-text search POST requests.

**Rationale**: Image responses are binary streams that don't benefit from `HybridCache` (blob storage has its own caching). Search POST requests have complex request bodies that make caching impractical and hit an external Azure Search index that has its own caching layer.

## Risks / Trade-offs

- **[Stale data after write]** → Mitigated by tag-based invalidation on all write operations. Absolute expiration provides a safety net.
- **[Memory pressure from L1 cache]** → `HybridCache` has built-in size limits and eviction. In-memory items are bounded by default. Monitor via Application Insights.
- **[NuGet package maturity]** → `Microsoft.Extensions.Caching.Hybrid` is an official Microsoft package released as part of the .NET ecosystem. The API is stable.
- **[Double caching during migration]** → Removing the existing `IDistributedCache` logic from `SqlDatabaseConcertRepository.GetUpcomingConcertsAsync` in the same change prevents double-caching.
