<!-- markdownlint-disable-file -->
# Implementation Review: In-Memory Caching for Controller GET Methods

## Metadata

- **Review date:** 2026-04-20
- **Plan:** [.copilot-tracking/plans/2026-04-20/in-memory-caching-controllers-plan.instructions.md](../../plans/2026-04-20/in-memory-caching-controllers-plan.instructions.md)
- **Changes log:** [.copilot-tracking/changes/2026-04-20/in-memory-caching-controllers-changes.md](../../changes/2026-04-20/in-memory-caching-controllers-changes.md)
- **Research:** [.copilot-tracking/research/2026-04-20/in-memory-caching-controllers-research.md](../../research/2026-04-20/in-memory-caching-controllers-research.md)
- **Reviewer:** GitHub Copilot (Task Reviewer mode)
- **Overall status:** ⚠️ Needs Rework — 2 Major findings (Q-01 cache-mutation race, Q-03 abstraction signature drift). All other phases passed.

## Summary

All 6 plan phases were independently validated by `RPI Validator` runs against the actual workspace, complemented by an inline implementation-quality pass and re-execution of the build and test commands. Build is clean (only the pre-existing unrelated `ASPDEPR007` warning); tests are 16 / 16 green. Two Major issues warrant a follow-up implementation pass before the change is "Complete":

- **Q-01** (Major): `ConcertController.GetAsync` mutates the cached `Concert` instance returned by HybridCache L1, which is racy under concurrent reads.
- **Q-03** (Major): `IGetEndpointCache.GetOrCreateAsync` signature deviates from the agreed shape (nullable expiration, widened `tags` to `IEnumerable<string>?`) and the deviation is not documented in the changes log.

### Severity counts

| Severity | RPI Phase 1–6 | Quality | Total |
|----------|---------------|---------|-------|
| Critical | 0             | 0       | 0     |
| Major    | 1             | 2       | 3     |
| Minor    | 7             | 4       | 11    |
| Info     | 7             | 3       | 10    |

## Per-phase RPI validation

| Phase | Status | Headlines | Validation file |
|-------|--------|-----------|-----------------|
| 1 — Shared cache abstraction | ⚠️ Partial | 1 Major (signature drift), 3 Minor, 5 Info | [.copilot-tracking/reviews/rpi/2026-04-20/in-memory-caching-controllers-plan-001-validation.md](rpi/2026-04-20/in-memory-caching-controllers-plan-001-validation.md) |
| 2 — API DI + cache keys | ✅ Passed | 0/0/0/2 | [.copilot-tracking/reviews/rpi/2026-04-20/in-memory-caching-controllers-plan-002-validation.md](rpi/2026-04-20/in-memory-caching-controllers-plan-002-validation.md) |
| 3 — API controllers wrap + invalidate | ✅ Passed | 0/0/0 | [.copilot-tracking/reviews/rpi/2026-04-20/in-memory-caching-controllers-plan-003-validation.md](rpi/2026-04-20/in-memory-caching-controllers-plan-003-validation.md) |
| 4 — Frontend DI, OutputCache, GET wrap | ✅ Passed | 0/0/2; 2 documented acceptable deviations | [.copilot-tracking/reviews/rpi/2026-04-20/in-memory-caching-controllers-plan-004-validation.md](rpi/2026-04-20/in-memory-caching-controllers-plan-004-validation.md) |
| 5 — Telemetry + tests | ✅ Passed | 0/0/1 (telemetry assertion missing) | [.copilot-tracking/reviews/rpi/2026-04-20/in-memory-caching-controllers-plan-005-validation.md](rpi/2026-04-20/in-memory-caching-controllers-plan-005-validation.md) |
| 6 — Full validation (build/test/smoke) | ✅ Passed | 0/0/1 (line-ref drift in plan); build & tests reproduced clean | [.copilot-tracking/reviews/rpi/2026-04-20/in-memory-caching-controllers-plan-006-validation.md](rpi/2026-04-20/in-memory-caching-controllers-plan-006-validation.md) |

## Implementation quality findings

Detailed findings: [.copilot-tracking/reviews/rpi/2026-04-20/in-memory-caching-controllers-plan-quality-validation.md](rpi/2026-04-20/in-memory-caching-controllers-plan-quality-validation.md)

| Id   | Severity | Area               | Summary |
|------|----------|--------------------|---------|
| Q-01 | Major    | Caching correctness | `ConcertController.GetAsync` mutates `concert.NumberOfTicketsForSale` on the cached object returned by HybridCache L1 — racy under concurrency. |
| Q-03 | Major    | Architecture / DI   | `IGetEndpointCache.GetOrCreateAsync` deviates from research (nullable `absoluteExpiration`, widened `tags` to `IEnumerable<string>?`); deviation undocumented. |
| Q-02 | Minor    | Caching correctness | Frontend `Search` `OutputCache` policy registered but not attached. |
| Q-04 | Minor    | Telemetry           | No `MeterListener` test verifies `Relecloud.Cache` `cache.hit` / `cache.miss` increments. |
| Q-05 | Minor    | Conventions         | `EXTEXP0018` suppression undocumented in changes log. |
| Q-06 | Minor    | Build               | `Relecloud.Tests` retarget to `net8.0-windows` reduces cross-platform portability (documented). |
| Q-07 | Minor    | Documentation       | Plan checklist line references point past the end of the details file. |

## Validation commands

| Command | Working dir | Exit code | Result |
|---------|-------------|-----------|--------|
| `dotnet build src/Relecloud.sln /property:GenerateFullPaths=true /consoleloggerparameters:NoSummary` | `d:\repos\1copilot\ReliableAppDemo` | 0 | Build succeeded — 0 errors, 1 pre-existing unrelated warning `ASPDEPR007`. All 4 projects produced. |
| `dotnet test src/Relecloud.Tests/Relecloud.Tests.csproj --nologo --verbosity:quiet` | `d:\repos\1copilot\ReliableAppDemo` | 0 | Failed 0, Passed **16**, Skipped 0, Total 16 (138 ms). |

Both reproduce the changes-log claims exactly.

## Missing work and deviations

**Documented in changes log (acceptable):**

- `HybridGetEndpointCache` and `NoOpGetEndpointCache` promoted from `internal sealed` to `public sealed` (cross-assembly DI requirement).
- `ConcertController.GetConcertsByIdAsync` return type changed `IAsyncEnumerable<Concert>` → `Task<ActionResult<IReadOnlyList<Concert>>>` (required for caching).
- Frontend `Search` OutputCache policy registered but not attached.
- `Relecloud.Tests` TFM changed from `net8.0` → `net8.0-windows`.
- No `AccountController` exists in the frontend — Step 4.12 skip-comment requirement satisfied for present controllers only.

**Not documented but observed:**

- `IGetEndpointCache.GetOrCreateAsync` signature drift (Q-03).
- `EXTEXP0018` pragma suppression (Q-05).

## Follow-up recommendations

### Required to close this review (rework)

- [ ] **Q-01:** In `ConcertController.GetAsync`, project the cached `Concert` to a fresh instance/DTO before assigning `NumberOfTicketsForSale`, or annotate the type as immutable so HybridCache enforces clones.
- [ ] **Q-03:** Restore `IGetEndpointCache.GetOrCreateAsync` to `IReadOnlyCollection<string>?` for `tags`; either keep `absoluteExpiration` required, or document the implicit 10-min default in XML comments and the changes log.

### Recommended (non-blocking)

- [ ] **Q-02:** Either remove the unused `Search` OutputCache policy or wire it with explicit empty-query handling.
- [ ] **Q-04:** Add a `MeterListener` test asserting `Relecloud.Cache` increments to lock in the telemetry contract (closes Phase 5 M-01).
- [ ] **Q-05:** Document the `EXTEXP0018` suppression in the changes log "Additional or Deviating Changes" section.
- [ ] **Q-07:** Update plan checklist references that point past the end of the details file.

### Deferred from scope (per planning log)

- WI-02: Replace the `IDistributedCache` repository-layer cache on `GetUpcomingConcertsAsync` with `HybridCache` to remove double-caching once both layers share one API.

### Discovered during review (informational)

- `TicketController.GetAsync(int id)` returns by id without an ownership check (pre-existing). Caching does not change the authorization story but the underlying endpoint is worth a separate hardening task.

## Overall status

⚠️ **Needs Rework** — fix Q-01 and Q-03, then this review can be re-run for sign-off. All other phase work was correctly executed and the build/test suite is green.
