# Data Model: In-Memory Caching for Controller GET Methods

**Phase**: 1 — Design & Contracts  
**Date**: 2026-03-18

## Overview

This feature introduces no new persisted entities. The data model describes the cache key structure and tag taxonomy used by `HybridCache` to store and invalidate cached responses.

## Cache Key Structure

Cache keys are opaque strings composed of `{entity}:{operation}:{identifier}` segments. They are constructed inline at each `GetOrCreateAsync` call site using interpolated strings (per HybridCache best practices).

### Key Catalog

| Key pattern | Return type | Tag(s) | TTL | Source method |
|------------|-------------|--------|-----|---------------|
| `concert:upcoming:{count}` | `IList<Concert>` | `concert` | 1 hour | `GetUpcomingConcertsAsync` |
| `concert:id:{id}` | `Concert?` | `concert` | 10 min | `GetConcertByIdAsync` |
| `concert:ids:{sorted-ids}` | `ICollection<Concert>` | `concert` | 10 min | `GetConcertsByIdAsync` |
| `ticket:id:{id}` | `Ticket?` | `ticket` | 10 min | `GetTicketByIdAsync` |
| `ticket:user:{userId}:{skip}:{take}` | `PagedResult<Ticket>` | `ticket` | 10 min | `GetAllTicketsAsync` |
| `ticket:count:{userId}` | `int` | `ticket` | 10 min | `GetCountForAllTicketsAsync` |
| `user:id:{id}` | `User?` | `user` | 10 min | `GetUserByIdAsync` |
| `search:suggest:{query}` | `ICollection<string>` | `search-suggestion` | 5 min | `SuggestAsync` (SearchController) |

### Key Construction Rules

1. All identifiers are internally generated (concert IDs are `int`, user IDs are `string` from Entra ID, ticket IDs are `int`).
2. For `GetConcertsByIds`, the `sorted-ids` segment is the comma-joined list of IDs sorted ascending to ensure deterministic keys regardless of input order.
3. For search suggestions, the `query` segment is trimmed and lowercased to normalize cache hits across trivially different inputs.
4. Keys stay well under the 1024-character default `MaximumKeyLength`.

## Tag Taxonomy

Tags group cache entries for bulk invalidation when write operations occur.

| Tag | Cached endpoints affected | Invalidated by |
|-----|--------------------------|----------------|
| `concert` | `GetUpcomingConcerts`, `GetConcertById`, `GetConcertsByIds` | `CreateConcertAsync`, `UpdateConcertAsync`, `DeleteConcertAsync` |
| `ticket` | `GetTicketById`, `GetAllTickets`, `GetCountForAllTickets` | Ticket purchase (via `CreateOrUpdateTicketNumbersAsync` path) |
| `user` | `GetUserById` | `CreateOrUpdateUserAsync` |
| `search-suggestion` | `SuggestConcerts` | Concert create/update/delete (suggestions depend on search index which updates on concert changes) |

## Invalidation Matrix

| Write operation | Tags invalidated |
|----------------|------------------|
| `CreateConcertAsync` | `concert`, `search-suggestion` |
| `UpdateConcertAsync` | `concert`, `search-suggestion` |
| `DeleteConcertAsync` | `concert`, `search-suggestion` |
| `CreateOrUpdateUserAsync` | `user` |
| `CreateOrUpdateTicketNumbersAsync` | `ticket` |
| Ticket purchase (via `TicketController.PurchaseTicketsAsync`) | `ticket` |

## Existing Entities (unchanged)

The following existing entities are cached but not modified by this feature:

- **Concert** (`Relecloud.Web.Models.ConcertContext.Concert`): Serialized as-is via `System.Text.Json`.
- **Ticket** (`Relecloud.Web.Models.ConcertContext.Ticket`): Serialized as-is. Note: `Ticket` includes a navigation property `Concert` that is populated via `.Include(t => t.Concert)` in `GetAllTicketsAsync` — the entire object graph is cached.
- **User** (`Relecloud.Web.Models.ConcertContext.User`): Serialized as-is.
- **PagedResult<T>** (`Relecloud.Web.Models.ConcertContext.PagedResult<T>`): Generic wrapper with `Data` list and `TotalCount`. Serialized as-is.
- **Customer** (`Relecloud.Web.Models.ConcertContext.Customer`): Not cached (only accessed during checkout writes).

## HybridCache Configuration Shape

```
HybridCacheOptions:
├── MaximumPayloadBytes: 1_048_576 (1 MB)
├── MaximumKeyLength: 1024 (default)
└── DefaultEntryOptions:
    ├── Expiration: 10 minutes (default for most lookups)
    └── LocalCacheExpiration: 10 minutes
```

Per-call overrides for specific TTLs:
- Upcoming concerts: `Expiration = 1 hour`, `LocalCacheExpiration = 1 hour`
- Search suggestions: `Expiration = 5 minutes`, `LocalCacheExpiration = 5 minutes`
