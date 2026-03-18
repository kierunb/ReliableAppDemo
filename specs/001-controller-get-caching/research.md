# Research: In-Memory Caching for Controller GET Methods

**Phase**: 0 — Outline & Research  
**Date**: 2026-03-18

## R1: Caching Technology Choice

**Decision**: Use `Microsoft.Extensions.Caching.Hybrid` (`HybridCache`) as the primary caching abstraction.

**Rationale**:
- First-party Microsoft package, production-ready, supports .NET 8.0+ (down to .NET Framework 4.7.2).
- Provides a unified API for L1 (in-process `IMemoryCache`) + L2 (out-of-process `IDistributedCache`/Redis) caching as a drop-in replacement for the current hand-rolled `IDistributedCache` logic.
- Built-in stampede protection: concurrent requests for the same key only trigger a single factory call; other callers wait for the result.
- Tag-based invalidation: group cache entries by entity type (e.g., `"concert"`, `"ticket"`) and invalidate all related entries in one call via `RemoveByTagAsync`.
- Configurable serialization: defaults to `System.Text.Json` (matches the existing serialization in `SqlDatabaseConcertRepository`).
- Maximum payload and key length limits prevent unbounded memory growth.

**Alternatives considered**:
| Alternative | Why rejected |
|-------------|-------------|
| `IMemoryCache` directly | No L2 distributed cache, no stampede protection, no tag-based invalidation. Would require manual serialization and coordination with Redis. |
| `IDistributedCache` (current approach) | Already in use for `UpcomingConcerts` but requires hand-rolled get/deserialize/serialize/set logic. No L1 in-memory layer, no stampede protection. `HybridCache` uses `IDistributedCache` as its L2 backend automatically. |
| Response caching middleware | Operates at the HTTP level (cache full responses). Not suitable for entity-level caching with per-entity invalidation. Would also cache error responses. |
| `LazyCache` (3rd party) | Community library, not first-party. Lacks L2 distributed cache support and tag-based invalidation. |

## R2: Compatibility with .NET 8.0

**Decision**: Install `Microsoft.Extensions.Caching.Hybrid` NuGet package into the API project.

**Rationale**:
- Per Microsoft docs: "The `HybridCache` library supports older .NET runtimes, down to .NET Framework 4.7.2 and .NET Standard 2.0."
- The project runs .NET 8.0 with `rollForward: latestFeature`. The package is fully supported.
- No SDK upgrade required.

**Alternatives considered**: None — the package explicitly supports the target runtime.

## R3: Integration with Existing Redis Configuration

**Decision**: Keep the existing `AddAzureStackExchangeRedisCache` / `AddDistributedMemoryCache` conditional registration. `HybridCache` discovers the registered `IDistributedCache` automatically as its L2 backend.

**Rationale**:
- `HybridCache` docs: "If the app has an `IDistributedCache` implementation, the `HybridCache` service uses it for secondary caching."
- No changes to Redis configuration or connection strings.
- In local development (no Redis), `DistributedMemoryCache` serves as L2, meaning both L1 and L2 are in-process — functionally identical to the current behavior.

**Alternatives considered**:
| Alternative | Why rejected |
|-------------|-------------|
| Remove `IDistributedCache` registration entirely | Would lose L2 distributed caching in production (Redis). HybridCache's L1 alone doesn't survive App Service restarts or scale-out. |
| Register Redis via `HybridCache` configuration | Not how HybridCache works — it discovers the existing `IDistributedCache`. Cleaner to keep the conditional pattern. |

## R4: Cache Invalidation Strategy

**Decision**: Use `HybridCache.RemoveByTagAsync` for entity-type-level invalidation (e.g., all concert-related entries) and `HybridCache.RemoveAsync` for individual key invalidation.

**Rationale**:
- Tags group entries by entity type (`"concert"`, `"ticket"`, `"user"`, `"search-suggestion"`).
- When a concert is created/updated/deleted, call `RemoveByTagAsync("concert")` to invalidate all concert-related cache entries (upcoming concerts, individual concert by ID, concerts by IDs).
- When a user is updated, call `RemoveByTagAsync("user")` to invalidate user entries.
- When tickets are purchased, call `RemoveByTagAsync("ticket")` to invalidate ticket entries.
- Tag invalidation is a logical operation — entries are treated as cache misses without actively removing them from L1/L2 stores. They expire naturally based on TTL.

**Alternatives considered**:
| Alternative | Why rejected |
|-------------|-------------|
| Individual key removal only | Would require tracking all cached keys for a given entity type. Error-prone when e.g., `GetUpcomingConcerts` and `GetConcertById(42)` both need invalidation on concert update. |
| Time-based expiration only (no active invalidation) | Would serve stale data for up to the TTL duration after writes. Unacceptable for admin operations where a created/edited concert should appear immediately. |

## R5: Cache Key Design

**Decision**: Use structured string keys with format `{entity}:{operation}:{identifier}`.

**Key patterns**:
| Endpoint | Key pattern | Tag(s) |
|----------|------------|--------|
| `GetUpcomingConcerts(count)` | `concert:upcoming:{count}` | `concert` |
| `GetConcertById(id)` | `concert:id:{id}` | `concert` |
| `GetConcertsByIds(ids)` | `concert:ids:{sorted-id-list}` | `concert` |
| `SuggestConcerts(query)` | `search:suggest:{normalized-query}` | `search-suggestion` |
| `GetTicketById(id)` | `ticket:id:{id}` | `ticket` |
| `GetAllTickets(userId, skip, take)` | `ticket:user:{userId}:{skip}:{take}` | `ticket` |
| `GetUserById(id)` | `user:id:{id}` | `user` |

**Rationale**:
- Uses internally generated identifiers only — no raw user input in keys (per security principle IV).
- Delimiter `:` prevents key collision (e.g., concert ID 42 vs. 421).
- Sorted ID lists for `GetConcertsByIds` ensure deterministic keys regardless of input order.
- Keys stay well under the 1024-character default limit.

## R6: Cache TTL Configuration

**Decision**: Configure TTLs per entity type via `HybridCacheEntryOptions` passed to each `GetOrCreateAsync` call.

| Entity type | Expiration (L1+L2) | LocalCacheExpiration (L1 only) | Rationale |
|------------|-------------------|-------------------------------|-----------|
| Upcoming concerts | 1 hour | 1 hour | Matches existing behavior. Concerts change infrequently. |
| Concert by ID | 10 minutes | 10 minutes | Individual lookups during a call session. |
| Concerts by IDs (cart) | 10 minutes | 10 minutes | Same as individual concert lookups. |
| Search suggestions | 5 minutes | 5 minutes | Suggestions change as search index updates. |
| Ticket by ID | 10 minutes | 10 minutes | Per-customer lookups during support. |
| Tickets by user | 10 minutes | 10 minutes | Same as individual ticket lookups. |
| User by ID | 10 minutes | 10 minutes | Per-customer profile lookups. |

**Rationale**: TTLs align with the spec's FR-006 defaults. `LocalCacheExpiration` is set equal to `Expiration` because L1 and L2 serve the same data freshness guarantee. Active invalidation via tags handles the "data changed before TTL" scenario.

## R7: Where to Add Caching — Repository vs Controller

**Decision**: Add `HybridCache` to `SqlDatabaseConcertRepository`, replacing the existing `IDistributedCache` usage. Also add `HybridCache` as a dependency to the search service caller in the `SearchController` (for suggestions only, since the search service interface doesn't own the cache).

**Rationale**:
- The repository already owns caching for `UpcomingConcerts`. Extending it to cover all read methods is the natural evolution.
- Keeps caching behind the `IConcertRepository` interface — controllers remain unaware of caching.
- `SuggestConcerts` calls `IConcertSearchService.SuggestAsync`. Since the search service has multiple implementations (Azure Search, SQL fallback, mock), caching is best applied at the controller level for suggestions — a thin wrapper around the service call.

**Alternatives considered**:
| Alternative | Why rejected |
|-------------|-------------|
| Add caching in controllers | Would duplicate caching logic across controllers. Controllers should delegate to services. |
| Add caching in each search service implementation | Would require modifying 3 implementations (Azure, SQL, mock). Caching at the caller (controller) is simpler for cross-cutting concerns. |

## R8: Observability — Cache Hit/Miss Logging

**Decision**: Use `ILogger` to emit structured log events at `LogLevel.Debug` for cache operations. `HybridCache` itself logs internally, but explicit repository-level logging provides domain context.

**Rationale**:
- Constitution V requires Application Insights telemetry. The existing middleware pipeline already captures request duration and dependency calls.
- Adding `ILogger.LogDebug("Cache {Status} for key {CacheKey}", ...)` in the repository ensures SC-004 (100% of cacheable endpoints emit hit/miss logs) is verifiable.
- `Debug` level avoids noise in production but is available when needed via log-level configuration.

**Alternatives considered**:
| Alternative | Why rejected |
|-------------|-------------|
| Rely solely on HybridCache internal logging | Doesn't include domain context (which entity, which operation). Harder to correlate with business events. |
| Custom Application Insights TelemetryClient events | Over-engineered for this feature. The existing telemetry pipeline captures dependency calls; adding explicit `TrackEvent` for every cache check is excessive. |

**Implementation pattern** for detecting hit vs. miss with `HybridCache.GetOrCreateAsync`:

```csharp
bool isCacheMiss = false;
var result = await cache.GetOrCreateAsync(
    cacheKey,
    async cancel =>
    {
        isCacheMiss = true;
        return await database.Concerts.FirstOrDefaultAsync(c => c.Id == id, cancel);
    },
    options,
    tags,
    cancellationToken);

logger.LogDebug("Cache {Status} for key {CacheKey}", isCacheMiss ? "Miss" : "Hit", cacheKey);
```

The factory is only invoked on a cache miss (L1 miss + L2 miss). If the factory is not invoked, the data was served from L1 or L2. This boolean-flag pattern satisfies FR-011 and SC-004.
