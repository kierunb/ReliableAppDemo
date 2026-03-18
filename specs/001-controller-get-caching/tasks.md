# Tasks: In-Memory Caching for Controller GET Methods (HybridCache)

**Input**: Design documents from `/specs/001-controller-get-caching/`
**Prerequisites**: plan.md (required), spec.md (required), research.md, data-model.md, contracts/

**Tests**: Included — the spec requires XUnit tests per constitution principle II.

**Organization**: Tasks are grouped by user story to enable independent implementation and testing of each story.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (e.g., US1, US2, US3)
- Include exact file paths in descriptions

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Install HybridCache package and register it in DI

- [ ] T001 Add `Microsoft.Extensions.Caching.Hybrid` NuGet package to `src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj`
- [ ] T002 Register `HybridCache` with `AddHybridCache()` and configure `HybridCacheOptions` (MaximumPayloadBytes=1MB, DefaultEntryOptions with 10-min expiration) in `src/Relecloud.Web.CallCenter.Api/Startup.cs`
- [ ] T003 [P] Extend `CacheKeys` with tag constants (`ConcertTag`, `TicketTag`, `UserTag`, `SearchSuggestionTag`) and TTL constants in `src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs`

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Replace existing hand-rolled `IDistributedCache` logic with `HybridCache` in the repository constructor

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

- [ ] T004 Replace `IDistributedCache` with `HybridCache` in `SqlDatabaseConcertRepository` constructor and field in `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs`
- [ ] T005 Add `Microsoft.Extensions.Caching.Hybrid` NuGet package to `src/Relecloud.Tests/Relecloud.Tests.csproj` for test project access to HybridCache

**Checkpoint**: Foundation ready — HybridCache injected, user story implementation can now begin

---

## Phase 3: User Story 1 — Faster Concert Browsing (Priority: P1) 🎯 MVP

**Goal**: Cache upcoming concerts, concert-by-ID, and concerts-by-IDs with tag-based invalidation on write operations

**Independent Test**: Request upcoming concerts twice; second request served from cache. Create/update/delete a concert; next GET returns fresh data.

### Implementation for User Story 1

- [ ] T006 [US1] Refactor `GetUpcomingConcertsAsync` to use `HybridCache.GetOrCreateAsync` with key `concert:upcoming:{count}`, tag `["concert"]`, and 1-hour TTL in `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs`
- [ ] T007 [US1] Add caching to `GetConcertByIdAsync` using `HybridCache.GetOrCreateAsync` with key `concert:id:{id}`, tag `["concert"]`, and 10-min TTL in `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs`
- [ ] T008 [US1] Add caching to `GetConcertsByIdAsync` using `HybridCache.GetOrCreateAsync` with key `concert:ids:{sorted-ids}`, tag `["concert"]`, and 10-min TTL in `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs`
- [ ] T009 [US1] Replace `cache.Remove(CacheKeys.UpcomingConcerts)` with `HybridCache.RemoveByTagAsync("concert", "search-suggestion")` in `CreateConcertAsync`, `UpdateConcertAsync`, and `DeleteConcertAsync` in `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs`
- [ ] T010 [US1] Add `ILogger` cache-hit/miss debug logging to `GetUpcomingConcertsAsync`, `GetConcertByIdAsync`, and `GetConcertsByIdAsync` in `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs`

### Tests for User Story 1

- [ ] T011 [P] [US1] Create test class `HybridCacheConcertRepositoryTests` with `GetUpcomingConcertsAsync_CacheEmpty_QueriesDatabaseAndCachesResult` and `GetUpcomingConcertsAsync_CachePopulated_ReturnsCachedData` in `src/Relecloud.Tests/HybridCacheConcertRepositoryTests.cs`
- [ ] T012 [P] [US1] Add test `CreateConcertAsync_Succeeds_InvalidatesConcertTag` verifying cache invalidation after concert creation in `src/Relecloud.Tests/HybridCacheConcertRepositoryTests.cs`

**Checkpoint**: At this point, User Story 1 should be fully functional and testable independently

---

## Phase 4: User Story 2 — Cached Concert Detail and Search Suggestions (Priority: P2)

**Goal**: Cache concert-by-ID lookups and search suggestions with per-endpoint TTLs and invalidation

**Independent Test**: Request a concert by ID twice; second request served from cache. Request suggestions twice; second request cached. Update a concert; concert and suggestion caches invalidated.

### Implementation for User Story 2

- [ ] T013 [US2] Add `HybridCache` dependency to `SearchController` constructor and cache `SuggestConcertsAsync` with key `search:suggest:{normalized-query}`, tag `["search-suggestion"]`, and 5-min TTL in `src/Relecloud.Web.CallCenter.Api/Controllers/SearchController.cs`
- [ ] T014 [US2] Add `ILogger` cache-hit/miss debug logging for suggestion caching in `src/Relecloud.Web.CallCenter.Api/Controllers/SearchController.cs`

### Tests for User Story 2

- [ ] T015 [P] [US2] Add test `GetConcertByIdAsync_CachePopulated_ReturnsCachedConcert` and `GetConcertByIdAsync_ConcertUpdated_ReturnsFreshData` in `src/Relecloud.Tests/HybridCacheConcertRepositoryTests.cs`
- [ ] T016 [P] [US2] Create test class `HybridCacheSearchControllerTests` with `SuggestConcertsAsync_CacheEmpty_CallsServiceAndCachesResult` and `SuggestConcertsAsync_CachePopulated_ReturnsCachedSuggestions` in `src/Relecloud.Tests/HybridCacheSearchControllerTests.cs`

**Checkpoint**: At this point, User Stories 1 AND 2 should both work independently

---

## Phase 5: User Story 3 — Cached Ticket and User Lookups (Priority: P3)

**Goal**: Cache ticket-by-ID, tickets-by-user (paginated), ticket-count, and user-by-ID with tag-based invalidation on writes

**Independent Test**: Request tickets for a user twice; second request cached. Update a user; user cache invalidated. Purchase ticket; ticket cache invalidated.

### Implementation for User Story 3

- [ ] T017 [P] [US3] Add caching to `GetTicketByIdAsync` using `HybridCache.GetOrCreateAsync` with key `ticket:id:{id}`, tag `["ticket"]`, and 10-min TTL in `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs`
- [ ] T018 [P] [US3] Add caching to `GetAllTicketsAsync` using `HybridCache.GetOrCreateAsync` with key `ticket:user:{userId}:{skip}:{take}`, tag `["ticket"]`, and 10-min TTL in `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs`
- [ ] T019 [P] [US3] Add caching to `GetCountForAllTicketsAsync` using `HybridCache.GetOrCreateAsync` with key `ticket:count:{userId}`, tag `["ticket"]`, and 10-min TTL in `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs`
- [ ] T020 [P] [US3] Add caching to `GetUserByIdAsync` using `HybridCache.GetOrCreateAsync` with key `user:id:{id}`, tag `["user"]`, and 10-min TTL in `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs`
- [ ] T021 [US3] Add `HybridCache.RemoveByTagAsync("user")` to `CreateOrUpdateUserAsync` in `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs`
- [ ] T021b [US3] Add `HybridCache` dependency to `TicketManagementService` constructor and call `HybridCache.RemoveByTagAsync("ticket")` after `SaveChangesAsync()` in `ReserveTicketsAsync` in `src/Relecloud.Web.CallCenter.Api/Services/TicketManagementService/TicketManagementService.cs`
- [ ] T022 [US3] Add `ILogger` cache-hit/miss debug logging to `GetTicketByIdAsync`, `GetAllTicketsAsync`, `GetCountForAllTicketsAsync`, and `GetUserByIdAsync` in `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/SqlDatabaseConcertRepository.cs`

### Tests for User Story 3

- [ ] T023 [P] [US3] Create test class `HybridCacheTicketRepositoryTests` with `GetAllTicketsAsync_CachePopulated_ReturnsCachedTickets` and `GetTicketByIdAsync_CacheEmpty_QueriesDatabaseAndCaches` in `src/Relecloud.Tests/HybridCacheTicketRepositoryTests.cs`
- [ ] T024 [P] [US3] Create test class `HybridCacheUserRepositoryTests` with `GetUserByIdAsync_CachePopulated_ReturnsCachedUser` and `CreateOrUpdateUserAsync_Succeeds_InvalidatesUserTag` in `src/Relecloud.Tests/HybridCacheUserRepositoryTests.cs`

**Checkpoint**: All user stories should now be independently functional

---

## Phase 6: Polish & Cross-Cutting Concerns

**Purpose**: Validation, cleanup, and build verification

- [ ] T025 [P] Verify both projects build with zero warnings: `dotnet build src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj` and `dotnet build src/Relecloud.Web.CallCenter/Relecloud.Web.CallCenter.csproj`
- [ ] T026 [P] Run full test suite: `dotnet test src/Relecloud.Tests/Relecloud.Tests.csproj` and confirm all tests pass
- [ ] T027 Run quickstart.md validation steps to confirm end-to-end caching behavior

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies — can start immediately
- **Foundational (Phase 2)**: Depends on Setup (T001 must complete before T004)
- **User Story 1 (Phase 3)**: Depends on Foundational (T004 must complete before T006–T010)
- **User Story 2 (Phase 4)**: Depends on Setup (T001–T003). T013 is independent of Phase 3; T015 depends on T007 from Phase 3.
- **User Story 3 (Phase 5)**: Depends on Foundational (T004). Independent of Phases 3 and 4.
- **Polish (Phase 6)**: Depends on all user stories being complete

### User Story Dependencies

- **User Story 1 (P1)**: Can start after Foundational (Phase 2) — No dependencies on other stories
- **User Story 2 (P2)**: Can start after Phase 1 for T013 (SearchController change is independent). T015 depends on T007 from US1.
- **User Story 3 (P3)**: Can start after Foundational (Phase 2) — No dependencies on other stories

### Within Each User Story

- Implementation tasks before tests (tests validate the implementation)
- Read-method caching before write-method invalidation
- Logging after caching logic is in place
- Story complete before moving to next priority

### Parallel Opportunities

- T002 and T003 can run in parallel (different files in Phase 1)
- T004 and T005 can run in parallel (different projects in Phase 2)
- T011 and T012 can run in parallel (different test methods in same file)
- T015 and T016 can run in parallel (different test files)
- T017, T018, T019, T020 can all run in parallel (different methods, same file but no dependencies between them)
- T023 and T024 can run in parallel (different test files)
- T025 and T026 can run in parallel (build and test are independent validations)

---

## Parallel Example: User Story 1

```text
            T006 (GetUpcomingConcerts cache)
           /
T004 ─────── T007 (GetConcertById cache)          T011 (test: cache hit/miss)
           \                                      /
            T008 (GetConcertsByIds cache)         T012 (test: invalidation)
           \                                     /
            T009 (invalidation) → T010 (logging) → tests
```

## Parallel Example: User Story 3

```text
            T017 (GetTicketById cache)     ─┐        T023 (ticket tests)
           /                                 |       /
T004 ─────── T018 (GetAllTickets cache)    ──┼─ T022 (logging)
           \                                 |       \
            T019 (GetCountForAll cache)    ─┘        T024 (user tests)
           \
            T020 (GetUserById cache) → T021 (user invalidation)
```

---

## Implementation Strategy

1. **MVP scope**: Phase 1 + Phase 2 + Phase 3 (User Story 1). This delivers caching for the highest-traffic concert endpoints — the primary value.
2. **Incremental delivery**: After MVP, Phase 4 (concerts detail + search suggestions) and Phase 5 (tickets + users) can be done independently.
3. **Total effort**: 27 tasks total.
4. **Files modified**: 4 existing files (`Startup.cs`, `CacheKeys.cs`, `SqlDatabaseConcertRepository.cs`, `SearchController.cs`) + 1 package reference + 4 new test files.
