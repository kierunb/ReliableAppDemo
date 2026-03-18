## ADDED Requirements

### Requirement: HybridCache service registration
The API project SHALL register `HybridCache` in `Startup.ConfigureServices` so it is available for dependency injection across all controllers. The registration SHALL use the existing `IDistributedCache` (Redis or in-memory fallback) as the L2 backing store.

#### Scenario: HybridCache registered with Redis in production
- **WHEN** the API starts with a valid `App:RedisCache:ConnectionString` configuration
- **THEN** `HybridCache` SHALL be available via DI with Redis as the L2 distributed cache

#### Scenario: HybridCache registered with in-memory fallback in local development
- **WHEN** the API starts without a Redis connection string
- **THEN** `HybridCache` SHALL be available via DI using the in-memory distributed cache fallback

### Requirement: Concert GET by ID uses HybridCache
The `ConcertController.GetAsync(int id)` endpoint SHALL cache concert data using `HybridCache.GetOrCreateAsync` with a cache key derived from the concert ID, tagged with `"concert"`.

#### Scenario: Cache miss for concert by ID
- **WHEN** a GET request is made to `/api/Concert/{id}` and no cached entry exists
- **THEN** the system SHALL fetch the concert from the repository, store it in the cache with an absolute expiration of 5 minutes, and return the concert data

#### Scenario: Cache hit for concert by ID
- **WHEN** a GET request is made to `/api/Concert/{id}` and a valid cached entry exists
- **THEN** the system SHALL return the cached concert data without querying the repository

### Requirement: Upcoming concerts GET uses HybridCache
The `ConcertController.GetUpcomingConcertsAsync` endpoint SHALL cache the list of upcoming concerts using `HybridCache.GetOrCreateAsync` with a cache key that includes the count parameter, tagged with `"concert"`.

#### Scenario: Cache miss for upcoming concerts
- **WHEN** a GET request is made to `/api/Concert/GetUpcomingConcerts/{count}` and no cached entry exists
- **THEN** the system SHALL fetch upcoming concerts from the repository, store them in the cache with an absolute expiration of 1 hour, and return the data

#### Scenario: Cache hit for upcoming concerts
- **WHEN** a GET request is made to `/api/Concert/GetUpcomingConcerts/{count}` and a valid cached entry exists
- **THEN** the system SHALL return the cached data without querying the repository

### Requirement: Concerts GET by IDs uses HybridCache
The `ConcertController.GetConcertsByIdAsync` endpoint SHALL cache results using `HybridCache.GetOrCreateAsync` with a cache key derived from the sorted list of IDs, tagged with `"concert"`.

#### Scenario: Cache miss for concerts by IDs
- **WHEN** a GET request is made to `/api/Concert/GetConcertsByIds` and no cached entry exists for the requested IDs
- **THEN** the system SHALL fetch concerts from the repository, store them in the cache with an absolute expiration of 5 minutes, and return the data

#### Scenario: Cache hit for concerts by IDs
- **WHEN** a GET request is made to `/api/Concert/GetConcertsByIds` and a valid cached entry exists
- **THEN** the system SHALL return the cached data without querying the repository

### Requirement: Ticket GET by ID uses HybridCache
The `TicketController.GetAsync(int id)` endpoint SHALL cache ticket data using `HybridCache.GetOrCreateAsync` with a cache key derived from the ticket ID, tagged with `"ticket"`.

#### Scenario: Cache miss for ticket by ID
- **WHEN** a GET request is made to `/api/Ticket/{id}` and no cached entry exists
- **THEN** the system SHALL fetch the ticket from the repository, store it in the cache with an absolute expiration of 5 minutes, and return the ticket data

#### Scenario: Cache hit for ticket by ID
- **WHEN** a GET request is made to `/api/Ticket/{id}` and a valid cached entry exists
- **THEN** the system SHALL return the cached ticket data without querying the repository

### Requirement: All tickets for user GET uses HybridCache
The `TicketController.GetAllTicketsAsync` endpoint SHALL cache paginated ticket results using `HybridCache.GetOrCreateAsync` with a cache key derived from the user ID, skip, and take parameters, tagged with `"ticket"`.

#### Scenario: Cache miss for user tickets
- **WHEN** a GET request is made to `/api/Ticket/ForUser/{userId}` and no cached entry exists
- **THEN** the system SHALL fetch tickets from the repository, store them in the cache with an absolute expiration of 2 minutes, and return the data

#### Scenario: Cache hit for user tickets
- **WHEN** a GET request is made to `/api/Ticket/ForUser/{userId}` and a valid cached entry exists
- **THEN** the system SHALL return the cached data without querying the repository

### Requirement: User GET by ID uses HybridCache
The `UserController.GetAsync(string id)` endpoint SHALL cache user data using `HybridCache.GetOrCreateAsync` with a cache key derived from the user ID, tagged with `"user"`.

#### Scenario: Cache miss for user by ID
- **WHEN** a GET request is made to `/api/User/{id}` and no cached entry exists
- **THEN** the system SHALL fetch the user from the repository, store it in the cache with an absolute expiration of 10 minutes, and return the user data

#### Scenario: Cache hit for user by ID
- **WHEN** a GET request is made to `/api/User/{id}` and a valid cached entry exists
- **THEN** the system SHALL return the cached user data without querying the repository

### Requirement: Search suggestions GET uses HybridCache
The `SearchController.SuggestConcertsAsync` endpoint SHALL cache suggestion results using `HybridCache.GetOrCreateAsync` with a cache key derived from the query string, tagged with `"search"`.

#### Scenario: Cache miss for search suggestions
- **WHEN** a GET request is made to `/api/Search/SuggestConcerts?query=...` and no cached entry exists
- **THEN** the system SHALL fetch suggestions from the search service, store them in the cache with an absolute expiration of 5 minutes, and return the data

#### Scenario: Cache hit for search suggestions
- **WHEN** a GET request is made to `/api/Search/SuggestConcerts?query=...` and a valid cached entry exists
- **THEN** the system SHALL return the cached data without querying the search service

### Requirement: Cache invalidation on concert write operations
When a concert is created, updated, or deleted, the system SHALL invalidate all cache entries tagged with `"concert"` using `HybridCache.RemoveByTagAsync`.

#### Scenario: Cache invalidated on concert create
- **WHEN** a new concert is successfully created via POST `/api/Concert`
- **THEN** all cache entries tagged with `"concert"` SHALL be invalidated

#### Scenario: Cache invalidated on concert update
- **WHEN** a concert is successfully updated via PUT `/api/Concert`
- **THEN** all cache entries tagged with `"concert"` SHALL be invalidated

#### Scenario: Cache invalidated on concert delete
- **WHEN** a concert is successfully deleted via DELETE `/api/Concert/{id}`
- **THEN** all cache entries tagged with `"concert"` SHALL be invalidated

### Requirement: Cache invalidation on user write operations
When a user is created or updated, the system SHALL invalidate all cache entries tagged with `"user"` using `HybridCache.RemoveByTagAsync`.

#### Scenario: Cache invalidated on user create or update
- **WHEN** a user is successfully created or updated via PATCH `/api/User`
- **THEN** all cache entries tagged with `"user"` SHALL be invalidated

### Requirement: Cache invalidation on ticket purchase
When tickets are purchased, the system SHALL invalidate all cache entries tagged with `"ticket"` using `HybridCache.RemoveByTagAsync`.

#### Scenario: Cache invalidated after ticket purchase
- **WHEN** tickets are successfully purchased via POST `/api/Ticket/Purchase`
- **THEN** all cache entries tagged with `"ticket"` SHALL be invalidated

### Requirement: Remove legacy repository-level caching
The existing manual `IDistributedCache` caching in `SqlDatabaseConcertRepository.GetUpcomingConcertsAsync` SHALL be removed to prevent double-caching with the new controller-level `HybridCache`.

#### Scenario: Repository fetches data directly without caching
- **WHEN** `SqlDatabaseConcertRepository.GetUpcomingConcertsAsync` is called
- **THEN** it SHALL query the database directly and return the results without interacting with `IDistributedCache`
