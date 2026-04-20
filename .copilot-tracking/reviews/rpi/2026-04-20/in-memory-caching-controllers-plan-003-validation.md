<!-- markdownlint-disable-file -->
# RPI Validation: in-memory-caching-controllers-plan — Phase 3 (API controllers)

* **Plan**: [.copilot-tracking/plans/2026-04-20/in-memory-caching-controllers-plan.instructions.md](../../../plans/2026-04-20/in-memory-caching-controllers-plan.instructions.md)
* **Changes log**: [.copilot-tracking/changes/2026-04-20/in-memory-caching-controllers-changes.md](../../../changes/2026-04-20/in-memory-caching-controllers-changes.md)
* **Research**: [.copilot-tracking/research/2026-04-20/in-memory-caching-controllers-research.md](../../../research/2026-04-20/in-memory-caching-controllers-research.md)
* **Details**: [.copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md](../../../details/2026-04-20/in-memory-caching-controllers-details.md)
* **Phase**: 3 — API controllers — wrap GET actions and invalidate on writes (Steps 3.1–3.11)
* **Status**: **Passed**

## Coverage Summary

| Step | Description | Status | Evidence |
|------|-------------|--------|----------|
| 3.1  | `ConcertController.GetAsync(id)` cached, live `NumberOfTicketsForSale` recomputed after cache | Pass | [ConcertController.cs L39-L65](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs#L39-L65) |
| 3.2  | `GetConcertsByIdAsync` materialized + cached, normalized id-list key | Pass | [ConcertController.cs L220-L247](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs#L220-L247) |
| 3.3  | `GetUpcomingConcertsAsync` left un-wrapped at controller layer with explanatory comment (WI-02) | Pass | [ConcertController.cs L205-L216](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs#L205-L216) |
| 3.4  | `Create/Update/Delete` invalidate by `ConcertsTag` (+ `ConcertTag(id)` for update/delete) on success | Pass | [Create L96](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs#L96), [Update L147-L148](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs#L147-L148), [Delete L194-L195](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs#L194-L195) |
| 3.5  | `TicketController.GetAsync(id)` cached 1 min, tag `TicketTag(id)` | Pass | [TicketController.cs L46-L70](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/TicketController.cs#L46-L70) |
| 3.6  | `TicketController.GetAllTicketsAsync` cached 2 min at `/ForUser/{userId}`, key incl. `userId+skip+take` | Pass | [TicketController.cs L72-L92](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/TicketController.cs#L72-L92) |
| 3.7  | `PurchaseTicketsAsync` invalidates `TicketsTag(userId)` + `ConcertsTag` on success | Pass | [TicketController.cs L188-L189](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/TicketController.cs#L188-L189) |
| 3.8  | `UserController.GetAsync` cached 5 min `UserTag(id)`; `CreateOrUpdate` invalidates | Pass | [UserController.cs L34-L57](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/UserController.cs#L34-L57), [L74](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/UserController.cs#L74) |
| 3.9  | `ImageController` has skip-caching documenting comment | Pass | [ImageController.cs L11-L13](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/ImageController.cs#L11-L13) |
| 3.10 | `SearchController.SuggestConcertsAsync` cached 5 min `ConcertsTag`; empty-query bypass | Pass | [SearchController.cs L52-L70](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/SearchController.cs#L52-L70) |
| 3.11 | API build succeeds | Pass | Changes log "Validation": `dotnet build src/Relecloud.sln` — 0 errors |

## Findings

No Critical, Major, or Minor findings. All 11 steps implement the documented intent with the agreed deviations from the changes log.

### Notes (informational, not findings)

* **Documented deviation accepted (Step 3.2)**: Return type changed from `IAsyncEnumerable<Concert>` to `Task<ActionResult<IReadOnlyList<Concert>>>` (required to materialize before caching). Recorded in changes log §"Additional or Deviating Changes" and matches details Step 3.2. Wire-format is semantically equivalent (JSON array). Cache key uses `ids.OrderBy(i => i)` ensuring order-independence, exactly as specified — see [ConcertController.cs L235](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs#L235).
* **Step 3.1 ordering verified**: `concert.NumberOfTicketsForSale = await CountAvailableTicketsAsync(concert.Id);` runs AFTER the cache miss/hit and BEFORE `Ok(concert)` ([L57](../../../../src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs#L57)), so live availability is preserved on every request. The cached payload may carry a stale value, but it is overwritten before serialization — matches the plan's intent.
* **Step 3.3 wording**: comment cites `SqlDatabaseConcertRepository.GetUpcomingConcertsAsync, 1h TTL` and links follow-on `WI-02` exactly as the details required.
* **Step 3.4 success-only invalidation**: All three writes invalidate AFTER the awaited repo call returns and BEFORE the action result is constructed, inside the `try` block. Exceptions from the repo skip the invalidation (correct). Validation `BadRequest` short-circuits also skip invalidation.
* **Step 3.5 keying**: Cache key omits the userId because `[Authorize]` runs first and ticket ids are globally unique. Matches the explicit guidance in details Step 3.5.
* **Step 3.7 ordering**: Tag eviction runs after the successful `CapturePaymentAsync` and before `Accepted(...)`. Reservation-failure / pre-auth-failure branches return `BadRequest` and skip invalidation (correct).
* **Step 3.10 normalization**: Cache key uses `query.Trim().ToLowerInvariant()`; bypass calls `SuggestAsync(query)` directly with the original (whitespace) value, matching details Step 3.10 exactly.
* **CacheKeys helpers** required by Phase 3 are all present in [Infrastructure/CacheKeys.cs](../../../../src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs) — `ConcertsTag`, `ConcertTag`, `TicketsTag`, `TicketTag`, `UserTag`, `Concert`, `ConcertsByIds`, `Ticket`, `Tickets`, `User`, `Suggest`.

## Coverage Assessment

* **Plan items covered**: 11 / 11 (100%).
* **Files modified for Phase 3** (per changes log) verified on disk: 5 / 5 controllers + `Infrastructure/CacheKeys.cs`.
* **Behavioral preconditions** preserved: live ticket availability (3.1), success-only invalidation (3.4, 3.7, 3.8), repo-layer cache untouched (3.3), empty-query bypass (3.10), authorization unchanged (3.5, 3.6).
* **Build evidence**: changes log records `dotnet build src/Relecloud.sln` succeeding with 0 errors and only one pre-existing unrelated `ASPDEPR007` warning — satisfies Step 3.11.

## Clarifying Questions

None — all Phase 3 items had sufficient evidence in the controller files, infrastructure file, and changes log to confirm completion against plan and details.

## Recommended Next Validations

* [ ] Phase 4 (frontend controllers, OutputCache wiring, write-side invalidation including `IOutputCacheStore.EvictByTagAsync`).
* [ ] Phase 5 (telemetry counters in `HybridGetEndpointCache`, XUnit tests in `src/Relecloud.Tests`).
* [ ] Phase 6 (full solution build + test run + `App:Cache:Enabled=false` no-op smoke test).
* [ ] Cross-cutting: confirm Phase 3 invalidation tags match the keys actually written in Phase 4 frontend controllers (tag-string parity between API `CacheKeys` and frontend `CacheKeys`).
