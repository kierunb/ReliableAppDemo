<!-- markdownlint-disable-file -->
# RPI Validation — Phase 1: Shared cache abstraction in `Relecloud.Web.Models`

| Field | Value |
|---|---|
| Plan | [.copilot-tracking/plans/2026-04-20/in-memory-caching-controllers-plan.instructions.md](../../../plans/2026-04-20/in-memory-caching-controllers-plan.instructions.md) |
| Details | [.copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md](../../../details/2026-04-20/in-memory-caching-controllers-details.md) |
| Research | [.copilot-tracking/research/2026-04-20/in-memory-caching-controllers-research.md](../../../research/2026-04-20/in-memory-caching-controllers-research.md) |
| Changes Log | [.copilot-tracking/changes/2026-04-20/in-memory-caching-controllers-changes.md](../../../changes/2026-04-20/in-memory-caching-controllers-changes.md) |
| Phase | 1 — Shared cache abstraction in `Relecloud.Web.Models` (Steps 1.1–1.5) |
| Validation date | 2026-04-20 |
| Status | **Partial** (all steps implemented; one undocumented signature deviation must be resolved or accepted) |

## Coverage Summary

| Step | Description | Implemented | Evidence |
|---|---|---|---|
| 1.1 | Add `Microsoft.Extensions.Caching.Hybrid` PackageReference | Yes | [Relecloud.Web.Models.csproj#L10](../../../../src/Relecloud.Web.Models/Relecloud.Web.Models.csproj#L10) |
| 1.2 | Create `IGetEndpointCache` with XML docs | Yes (with deviation) | [IGetEndpointCache.cs](../../../../src/Relecloud.Web.Models/Caching/IGetEndpointCache.cs) |
| 1.3 | Create `HybridGetEndpointCache` | Yes (with deviations) | [HybridGetEndpointCache.cs](../../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs) |
| 1.4 | Create `NoOpGetEndpointCache` | Yes (with deviation) | [NoOpGetEndpointCache.cs](../../../../src/Relecloud.Web.Models/Caching/NoOpGetEndpointCache.cs) |
| 1.5 | Build Models project | Yes | `dotnet build src/Relecloud.Web.Models/Relecloud.Web.Models.csproj` — succeeded, 0 warnings, 0 errors |

Overall coverage of Phase 1 requirements: **5 / 5 steps satisfied** with deviations noted below.

## Findings

### Critical

_None._

### Major

#### M-01 — Interface signature deviates from research/details and is not documented in the changes log

* Plan/details require the verbatim signature from research lines 175–196:
  `ValueTask<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, ValueTask<T>> factory, TimeSpan absoluteExpiration, IReadOnlyCollection<string>? tags = null, CancellationToken cancellationToken = default);`
* Implementation at [IGetEndpointCache.cs#L28-L33](../../../../src/Relecloud.Web.Models/Caching/IGetEndpointCache.cs#L28-L33) instead declares:
  `ValueTask<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, ValueTask<T>> factory, TimeSpan? absoluteExpiration = null, IEnumerable<string>? tags = null, CancellationToken cancellationToken = default);`
* Two changes:
  1. `TimeSpan absoluteExpiration` (required) → `TimeSpan? absoluteExpiration = null` (optional).
  2. `IReadOnlyCollection<string>?` → `IEnumerable<string>?`.
* Behavioural impact:
  * Callers may now omit `absoluteExpiration`; on a hit/miss this falls through to `HybridCache.DefaultEntryOptions` (10 min — registered in [Startup.cs `AddGetEndpointCache`](../../../../src/Relecloud.Web.CallCenter.Api/Startup.cs)) instead of the per-endpoint TTLs the plan specifies (1, 2, 5, 10 min). A future caller could silently get the wrong TTL.
  * `IEnumerable<string>` permits deferred / re-enumerable sequences; `HybridCache.GetOrCreateAsync` enumerates tags more than once internally — passing a one-shot iterator would break tag eviction. The original `IReadOnlyCollection<string>` prevented this.
* The "Additional or Deviating Changes" section of the changes log only documents the `internal → public` visibility change; this signature change is not listed. Recommendation: either (a) tighten the signature back to the planned shape, or (b) explicitly add this deviation to the changes log with rationale.
* Evidence:
  * [IGetEndpointCache.cs#L28-L33](../../../../src/Relecloud.Web.Models/Caching/IGetEndpointCache.cs#L28-L33)
  * [HybridGetEndpointCache.cs#L13-L18](../../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs#L13-L18)
  * Plan / details specifying verbatim research code: details Lines 28–60.

### Minor

#### m-01 — Visibility deviation `internal sealed` → `public sealed`

* Details Step 1.3 / 1.4 explicitly call for `internal sealed`; both implementations are `public sealed`:
  * [HybridGetEndpointCache.cs#L7](../../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs#L7)
  * [NoOpGetEndpointCache.cs#L3](../../../../src/Relecloud.Web.Models/Caching/NoOpGetEndpointCache.cs#L3)
* This is **documented** in [the changes log "Additional or Deviating Changes" section](../../../changes/2026-04-20/in-memory-caching-controllers-changes.md) with the correct rationale (cross-assembly DI registration). Acceptable as-is; flagged Minor because the alternative (`InternalsVisibleTo` for the API/Frontend assemblies, or DI factory in Models) was not considered in the rationale.

#### m-02 — Phase 5 telemetry instrumentation present in Phase 1 deliverable

* The Phase 1 detail (research lines 198–230) shows `HybridGetEndpointCache.GetOrCreateAsync` as a thin pass-through to `HybridCache.GetOrCreateAsync`. The current implementation already includes the Phase 5.1 hit/miss/eviction counters and the `#pragma warning disable EXTEXP0018` block:
  * [HybridGetEndpointCache.cs#L5](../../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs#L5) (warning suppression)
  * [HybridGetEndpointCache.cs#L30-L53](../../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs#L30-L53) (`factoryInvoked` wrapper + counter increments)
  * [HybridGetEndpointCache.cs#L57-L70](../../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs#L57-L70) (eviction counters)
* This is the result of Phase 5.1 (also marked `[x]` in the plan) overwriting the same file. The Phase 5 changes-log entry "instrumented `GetOrCreateAsync` …" correctly records this. No functional regression for Phase 1; flagged Minor only because it complicates step-by-step phase auditing.

#### m-03 — `EXTEXP0018` warning suppression is undocumented

* `HybridCache` is shipped as `[Experimental("EXTEXP0018")]` in 9.0.x. The implementation suppresses the diagnostic ([HybridGetEndpointCache.cs#L5](../../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs#L5), [#L74](../../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs#L74)). The suppression is reasonable (the plan explicitly chose `HybridCache`), but neither the plan/details nor the changes log mentions it. Recommendation: add a single-line code comment justifying the suppression, or note it in the changes log.

### Info

* **i-01** — `CacheTelemetry.cs` was added under `src/Relecloud.Web.Models/Caching/` ([CacheTelemetry.cs](../../../../src/Relecloud.Web.Models/Caching/CacheTelemetry.cs)). This is Phase 5.1 work, not Phase 1, but it is a transitive compile dependency of `HybridGetEndpointCache.cs` in the current state of the file. The class is correctly `internal static` and follows the plan.
* **i-02** — XML doc coverage on `IGetEndpointCache` is complete: type, every member, every parameter, and `<remarks>` are present, satisfying the `csharp-docs` skill requirement for Step 1.2.
* **i-03** — `NoOpGetEndpointCache.GetOrCreateAsync` correctly forwards `cancellationToken` to the factory ([NoOpGetEndpointCache.cs#L11](../../../../src/Relecloud.Web.Models/Caching/NoOpGetEndpointCache.cs#L11)), matching the success criterion in Step 1.4.
* **i-04** — Build verification (Step 1.5) reproduced locally during this validation:
  `dotnet build src/Relecloud.Web.Models/Relecloud.Web.Models.csproj` → `Build succeeded. 0 Warning(s) 0 Error(s)`.
* **i-05** — Package version uses floating range `9.0.*` per the details ([Relecloud.Web.Models.csproj#L10](../../../../src/Relecloud.Web.Models/Relecloud.Web.Models.csproj#L10)). Floating versions are intentionally accepted by the plan but are worth noting for reproducibility audits.

## Recommendations

1. **Resolve M-01**: either restore the planned signature (`TimeSpan absoluteExpiration` required, `IReadOnlyCollection<string>?` tags) or add the deviation — with rationale and a brief callsite review — to the changes log "Additional or Deviating Changes" section.
2. Add a one-line code comment on the `#pragma warning disable EXTEXP0018` block explaining that `HybridCache` is intentionally adopted while still tagged experimental in 9.0.x (m-03).
3. Optional: update the changes log to also acknowledge that `HybridGetEndpointCache.cs` was authored once and amended again in Phase 5.1 (m-02), so reviewers don't expect a "Phase-1-only" version of the file.

## Recommended Next Validations (not completed in this session)

* [ ] Phase 2 — API DI registration & cache key extensions (`Startup.AddGetEndpointCache`, `CacheKeys.cs`, `appsettings.json`).
* [ ] Phase 3 — API controller wrapping & write-side invalidation (Concert/Ticket/User/Search/Image).
* [ ] Phase 4 — Frontend DI, OutputCache policies, and GET wrapping including `[OutputCache]` attribute placement.
* [ ] Phase 5 — Telemetry meter wiring and full XUnit test suite (cache-hit integration test).
* [ ] Phase 6 — Solution-wide build, test run, and `App:Cache:Enabled=false` smoke test parity.

## Clarifying Questions

1. Was the change of `absoluteExpiration` to optional (`TimeSpan?` with default `null`) intentional? If so, what is the expected behavior when callers omit it — should the registered `HybridCache.DefaultEntryOptions` (10 min) be used, or should the abstraction enforce an explicit per-endpoint TTL?
2. Was the change of the `tags` parameter type from `IReadOnlyCollection<string>?` to `IEnumerable<string>?` intentional, or should it be tightened back to prevent accidentally passing single-shot enumerators?
