# Feature Specification: In-Memory Caching for Controller GET Methods

**Feature Branch**: `001-controller-get-caching`  
**Created**: 2026-03-18  
**Status**: Draft  
**Input**: User description: "Implement in-memory caching in all controllers for get methods"

## User Scenarios & Testing *(mandatory)*

### User Story 1 — Faster Concert Browsing for Call Center Agents (Priority: P1)

A call center agent opens the concert listing page. The system returns the upcoming concerts from an in-memory cache instead of querying the database on every request. Subsequent agents hitting the same endpoint within the cache window receive near-instant responses.

**Why this priority**: The upcoming-concerts endpoint is the highest-traffic read path. It is the entry point for every customer call and directly impacts agent wait time.

**Independent Test**: Request the upcoming concerts endpoint twice in succession. The first request populates the cache; the second request returns the same data without a database round trip, and the response time is measurably lower.

**Acceptance Scenarios**:

1. **Given** the in-memory cache is empty, **When** a GET request is made to retrieve upcoming concerts, **Then** the system queries the data source, returns results, and stores them in the in-memory cache.
2. **Given** upcoming concerts are already cached, **When** a GET request is made to retrieve upcoming concerts, **Then** the system returns the cached data without querying the data source.
3. **Given** a concert is created, updated, or deleted, **When** the write operation completes, **Then** the cache entry for upcoming concerts is invalidated so the next GET request fetches fresh data.

---

### User Story 2 — Cached Concert Detail and Search Suggestions (Priority: P2)

An agent views a specific concert's details or uses autocomplete search suggestions. These frequently repeated lookups are served from the in-memory cache after the first request, reducing API response latency.

**Why this priority**: Concert detail and search suggestion endpoints are called repeatedly during a single customer call as agents browse options. Caching these reduces cumulative latency per call.

**Independent Test**: Request a concert by ID twice. The first request loads data from the data source; the second is served from the cache. Verify the same behavior for search suggestions with identical query strings.

**Acceptance Scenarios**:

1. **Given** a concert has not been requested recently, **When** a GET request fetches the concert by ID, **Then** the result is returned and cached.
2. **Given** the concert is already cached, **When** a GET request fetches the same concert ID, **Then** the cached result is returned.
3. **Given** that concert is updated or deleted, **When** the write operation completes, **Then** the cache entry for that concert ID is invalidated.
4. **Given** a search suggestion query has not been issued recently, **When** a GET request for suggestions is made, **Then** the result is returned and cached.
5. **Given** the same suggestion query is repeated within the cache window, **When** the GET request is made, **Then** the cached suggestion list is returned.

---

### User Story 3 — Cached Ticket and User Lookups (Priority: P3)

An agent views a customer's tickets or user profile. These endpoints use the in-memory cache so repeat lookups during the same support session do not incur additional data-source latency.

**Why this priority**: Ticket and user lookups are per-customer and therefore have lower cache hit rates than concerts, but they still benefit from caching during a single support session with multiple page navigations.

**Independent Test**: Request tickets for a user ID twice. Verify the second request is served from the cache. Repeat for user profile retrieval.

**Acceptance Scenarios**:

1. **Given** a user's tickets have not been requested recently, **When** a GET request fetches tickets for that user, **Then** the result is returned and cached.
2. **Given** the tickets are already cached, **When** the same GET request is repeated, **Then** the cached result is returned.
3. **Given** a ticket purchase completes for that user, **When** the purchase operation finishes, **Then** the cached ticket list for that user is invalidated.
4. **Given** a user profile has not been requested recently, **When** a GET request fetches the user by ID, **Then** the result is returned and cached.
5. **Given** the user profile is updated, **When** the update completes, **Then** the cache entry for that user ID is invalidated.

---

### Edge Cases

- What happens when the cache reaches its size limit? The system should use a bounded cache with an eviction policy (e.g., least-recently-used) so memory consumption does not grow unboundedly.
- What happens when a cached entry expires at the exact moment a request arrives? The system should handle the race gracefully — only one request populates the cache while concurrent readers wait or fall through to the data source.
- What happens when the data source is temporarily unreachable? If cached data exists (even stale), the system should return it rather than propagating an error. If no cache entry exists, the error propagates normally.
- What happens to ticket image requests? Ticket images (binary blobs) should NOT be cached in-memory because their size would exhaust the cache budget. They remain served directly from blob storage.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The system MUST cache the response of every GET endpoint on `ConcertController` (API) — `GetConcertById`, `GetUpcomingConcerts`, `GetConcertsByIds`.
- **FR-002**: The system MUST cache the response of the `SuggestConcerts` GET endpoint on `SearchController` (API).
- **FR-003**: The system MUST cache the response of every GET endpoint on `TicketController` (API) — `GetTicketById`, `GetAllTickets`.
- **FR-004**: The system MUST cache the response of the `GetUserById` GET endpoint on `UserController` (API).
- **FR-005**: The system MUST NOT cache the `GetTicketImage` GET endpoint on `ImageController` (API) because binary image payloads are too large for in-memory caching.
- **FR-006**: Each cache entry MUST have a configurable time-to-live (TTL). Default TTLs: 1 hour for upcoming concerts (matching the existing behavior), 10 minutes for individual entity lookups (concert by ID, user by ID, tickets by user), 5 minutes for search suggestions.
- **FR-007**: The system MUST invalidate relevant cache entries when a write operation (create, update, delete) modifies the underlying data.
- **FR-008**: The system MUST use a bounded in-memory cache with a maximum size limit to prevent unbounded memory growth.
- **FR-009**: The system MUST use unique, collision-free cache keys that incorporate the entity type and identifier (e.g., concert ID, user ID, query string).
- **FR-010**: Caching MUST be transparent to the caller — HTTP responses, status codes, and payload shapes MUST remain identical whether data is served from the cache or the data source.
- **FR-011**: The system MUST log a cache hit or miss event for each cacheable GET request to support observability.

### Key Entities

- **CacheEntry**: Represents a single cached response. Key attributes: cache key (string), cached value (serialized response), expiration time, entity type (for grouping / bulk invalidation).
- **CacheKey**: A structured identifier composed of entity type, endpoint name, and request parameters (IDs, query strings, pagination offsets).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Repeated GET requests for the same resource complete at least 50% faster on the second request compared to the first (cache-miss vs. cache-hit).
- **SC-002**: After a write operation (create, update, delete), the next GET request for the affected resource returns the updated data, not stale cached data.
- **SC-003**: Application memory usage remains within 20% of the pre-caching baseline under normal load, confirming the cache size limit is effective.
- **SC-004**: 100% of cacheable GET endpoints emit a cache-hit or cache-miss log entry, verifiable in the application log output.
- **SC-005**: All existing tests continue to pass after the caching layer is introduced, confirming no behavioral regressions.

## Assumptions

- The existing `IDistributedCache` registration (Redis / in-memory fallback) is retained as the L2 backend for `HybridCache`. The hand-rolled get/serialize/set logic currently in `SqlDatabaseConcertRepository` is replaced by `HybridCache.GetOrCreateAsync` calls. Caching is implemented at the repository layer for all endpoints except `SuggestConcerts`, which is cached at the `SearchController` level because `IConcertSearchService` has multiple implementations.
- In local development (no Redis configured), the in-memory cache serves as the only caching layer, which is acceptable because the fallback `DistributedMemoryCache` already operates in-memory.
- Cache TTL values listed in FR-006 are reasonable defaults; they can be tuned via configuration without code changes.
- The `SearchConcerts` POST endpoint on `SearchController` is excluded from caching because POST-based search with complex request bodies has a low cache-hit rate and high key-space cardinality.
