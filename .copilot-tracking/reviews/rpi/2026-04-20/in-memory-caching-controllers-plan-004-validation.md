<!-- markdownlint-disable-file -->
# RPI Validation: Phase 4 — Frontend project (DI registration, OutputCache policies, GET wrapping)

**Plan:** [.copilot-tracking/plans/2026-04-20/in-memory-caching-controllers-plan.instructions.md](../../../plans/2026-04-20/in-memory-caching-controllers-plan.instructions.md)
**Changes log:** [.copilot-tracking/changes/2026-04-20/in-memory-caching-controllers-changes.md](../../../changes/2026-04-20/in-memory-caching-controllers-changes.md)
**Research:** [.copilot-tracking/research/2026-04-20/in-memory-caching-controllers-research.md](../../../research/2026-04-20/in-memory-caching-controllers-research.md)
**Details:** [.copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md](../../../details/2026-04-20/in-memory-caching-controllers-details.md)
**Phase:** 4 (Steps 4.1 – 4.13)
**Status:** Passed (with one documented acceptable deviation)

## Executive Summary

| Severity | Count |
|---|---|
| Critical | 0 |
| Major | 0 |
| Minor | 2 |
| Acceptable deviation | 2 |

All 13 plan steps for Phase 4 are implemented and traceable to source. Frontend builds clean (0 errors, 0 new warnings). The two deviations called out in the changes log (`Search` OutputCache policy registered but not attached; no `AccountController` exists) are confirmed accurate and acceptable. Two minor documentation observations are recorded for traceability only.

## Step-by-step Verification

### Step 4.1 — HybridCache package on frontend csproj — Passed

[`Microsoft.Extensions.Caching.Hybrid` 9.0.* PackageReference](../../../../src/Relecloud.Web.CallCenter/Relecloud.Web.CallCenter.csproj#L22) is present alongside the existing `Microsoft.Extensions.Caching.StackExchangeRedis`. TFM is `net8.0` (compatible).

### Step 4.2 — `AddGetEndpointCache`, `AddOutputCacheServices`, and `app.UseOutputCache()` — Passed

* Private [`AddGetEndpointCache`](../../../../src/Relecloud.Web.CallCenter/Startup.cs#L67-L89) toggled by `App:Cache:Enabled`, registers `HybridCache` + `IGetEndpointCache → HybridGetEndpointCache` (or `NoOpGetEndpointCache` when disabled). Wrapped in `#pragma warning disable EXTEXP0018` to silence the experimental-API diagnostic — reasonable mitigation, no warning leak.
* Private [`AddOutputCacheServices`](../../../../src/Relecloud.Web.CallCenter/Startup.cs#L91-L111) registers base `NoCache()` policy plus `Home`, `ConcertList`, `ConcertDetails`, and `Search` policies with the TTLs/tags from the details document.
* Both methods called from [`ConfigureServices`](../../../../src/Relecloud.Web.CallCenter/Startup.cs#L63-L65) after `services.AddSession();`.
* [`app.UseOutputCache()`](../../../../src/Relecloud.Web.CallCenter/Startup.cs#L349) sits between `UseRouting`/`UseAuthentication`/`UseAuthorization`/`UseSession` and the endpoint mapping (`MapHealthChecks`, `MapControllerRoute`, `MapRazorPages`). Pipeline order is valid for output caching.

### Step 4.3 — `App:Cache` configuration in both appsettings — Passed

* [`appsettings.json`](../../../../src/Relecloud.Web.CallCenter/appsettings.json#L23-L26) — `"App": { "Cache": { "Enabled": true, "DefaultAbsoluteExpirationMinutes": 10 } }`.
* [`appsettings.Development.json`](../../../../src/Relecloud.Web.CallCenter/appsettings.Development.json#L8-L11) — same block.

### Step 4.4 — Frontend `Infrastructure/CacheKeys.cs` — Passed

[`CacheKeys`](../../../../src/Relecloud.Web.CallCenter/Infrastructure/CacheKeys.cs#L1-L24) preserves `UpcomingConcerts` (line 12) and adds `Version="v1"`, tags (`ConcertsTag`, `ConcertTag(int)`, `TicketsTag(string)`), and key helpers (`Concert`, `ConcertList`, `Search`, `Suggest`, `Tickets`). Mirrors the API helpers required by the frontend; no `User` helper (frontend has no user GET).

### Step 4.5 — `ConcertController.Index` wrapped + `[OutputCache("ConcertList")]` — Passed

[`Index`](../../../../src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs#L44-L62) carries `[OutputCache(PolicyName = "ConcertList")]` and wraps `GetUpcomingConcertsAsync(10)` via `cache.GetOrCreateAsync(CacheKeys.ConcertList(10), …, 10 min, [ConcertsTag])`.

### Step 4.6 — `ConcertController.Details` wrapped + `[OutputCache("ConcertDetails")]` + visibility check after fetch — Passed

[`Details`](../../../../src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs#L233-L259) carries `[OutputCache(PolicyName = "ConcertDetails")]`, wraps `GetConcertByIdAsync(id)` (5 min TTL, tags `ConcertsTag` + `ConcertTag(id)`) and applies `!User.IsInRole(Roles.Administrator) && !model.IsVisible` AFTER the cache fetch (line 250), so admins still see hidden concerts on cache hits.

### Step 4.7 — `ConcertController.Search` wrapped — Passed (with documented deviation)

[`Search`](../../../../src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs#L267-L291) early-returns when `request.Query` is null/empty, normalizes via `q={lower-trim}|p={page}|s={pageSize}`, wraps with `cache.GetOrCreateAsync` (2 min TTL, tag `ConcertsTag`).

* **Acceptable deviation (documented):** the `Search` OutputCache policy is registered in [`Startup.cs`](../../../../src/Relecloud.Web.CallCenter/Startup.cs#L107-L110) but NOT attached to the action via `[OutputCache]`. The changes log §"Additional or Deviating Changes" explains: attaching it would also cache the empty-query path unless an explicit early-return is added. The inner `IGetEndpointCache` layer satisfies the user-facing requirement of caching repeated searches.

### Step 4.8 — `ConcertController.Suggest` wrapped — Passed

[`Suggest`](../../../../src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs#L297-L319) bypasses the cache for null/empty queries and otherwise wraps with `cache.GetOrCreateAsync(CacheKeys.Suggest(query.Trim().ToLowerInvariant()), …, 5 min, [ConcertsTag])`.

### Step 4.9 — Skip comments on admin form GETs — Passed

`// Skipped: admin form load must always reflect current state.` appears above
[`Create [HttpGet]`](../../../../src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs#L67),
[`Edit [HttpGet]`](../../../../src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs#L116),
[`Delete [HttpGet]`](../../../../src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs#L173).

### Step 4.10 — Invalidate caches on Create/Edit/DeleteConfirmed — Passed

All three success branches call both layers exactly once each:

* [`Create [HttpPost]`](../../../../src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs#L92-L94) — `cache.RemoveByTagAsync(ConcertsTag)` + `outputCacheStore.EvictByTagAsync(ConcertsTag, default)` after `newConcertResult.Success`.
* [`Edit [HttpPost]`](../../../../src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs#L147-L150) — additionally calls `cache.RemoveByTagAsync(ConcertTag(model.Id))`.
* [`DeleteConfirmed`](../../../../src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs#L196-L199) — `RemoveByTagAsync(ConcertsTag)` + `RemoveByTagAsync(ConcertTag(id))` + `EvictByTagAsync(ConcertsTag, default)` on success.

`IGetEndpointCache` and `IOutputCacheStore` are constructor-injected ([lines 26-39](../../../../src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs#L26-L39)).

### Step 4.11 — `TicketController.Index` wrapped per-user/per-page — Passed

[`Index`](../../../../src/Relecloud.Web.CallCenter/Controllers/TicketController.cs#L36-L56) injects `IGetEndpointCache` and wraps with `CacheKeys.Tickets(userId, currentPage)`, 2-min TTL, tag `TicketsTag(userId)`. Class is `[Authorize]` and has no `[OutputCache]` attribute, satisfying the "do NOT apply OutputCache here" requirement.

### Step 4.12 — `HomeController` + skipped controllers — Passed

* [`HomeController.Index`](../../../../src/Relecloud.Web.CallCenter/Controllers/HomeController.cs#L15-L19) has `[OutputCache(PolicyName = "Home")]`. The `Home` policy is registered in [`AddOutputCacheServices`](../../../../src/Relecloud.Web.CallCenter/Startup.cs#L96-L98).
* [`HomeController.Error`](../../../../src/Relecloud.Web.CallCenter/Controllers/HomeController.cs#L21-L25) — skip comment present.
* [`CartController`](../../../../src/Relecloud.Web.CallCenter/Controllers/CartController.cs#L16) — `// Skipped: session/cookie-scoped state.`
* [`ImageController`](../../../../src/Relecloud.Web.CallCenter/Controllers/ImageController.cs#L12) — `// Skipped: binary content.`

* **Acceptable deviation (documented):** Plan also asks for a skip comment on `AccountController`, but no such controller exists in the frontend project (verified by enumerating `src/Relecloud.Web.CallCenter/Controllers/*.cs` — only `Cart`, `Concert`, `Home`, `Image`, `Ticket`). Authentication is wired via `Microsoft.Identity.Web.UI`. The changes log notes this accurately.

### Step 4.13 — Frontend build — Passed

Live verification: `dotnet build src/Relecloud.Web.CallCenter/Relecloud.Web.CallCenter.csproj` → 0 warnings, 0 errors. Solution build also clean (1 pre-existing unrelated `ASPDEPR007` warning on the API project's `IncludeOpenAPIAnalyzers` property; unrelated to caching changes).

## Findings (severity-graded)

### Critical — none

### Major — none

### Minor 1 — Plan/details Context Summary mis-states frontend TFM

The plan's Context Summary claims `Relecloud.Web.CallCenter.csproj` targets `net8.0-windows`, but [the actual TFM](../../../../src/Relecloud.Web.CallCenter/Relecloud.Web.CallCenter.csproj#L4) is `net8.0`. The HybridCache package is compatible with both; no code defect. Documentation-only.

### Minor 2 — Experimental-API pragma not mentioned in details

The implementation correctly suppresses `EXTEXP0018` around `AddHybridCache` ([Startup.cs L73-L82](../../../../src/Relecloud.Web.CallCenter/Startup.cs#L73-L82)). The details document does not mention the experimental warning suppression. Implementation is correct; details are silent. No defect — flagged so future maintainers don't remove the pragma.

### Acceptable deviations (already documented in changes log)

1. `Search` `OutputCache` policy registered in `Startup` but **not** attached to `ConcertController.Search`. Reasoned in changes log §"Additional or Deviating Changes". Inner `IGetEndpointCache` wrap satisfies the user-facing caching objective.
2. No `AccountController` exists, so the Step 4.12 skip-comment requirement applies only to controllers that exist. Documented in changes log.

## Coverage Assessment

| Step | Implemented | Evidence | Notes |
|---|---|---|---|
| 4.1 Package | ✅ | csproj L22 | |
| 4.2 DI + middleware | ✅ | Startup.cs L67-L111, L349 | |
| 4.3 appsettings | ✅ | both files | |
| 4.4 CacheKeys | ✅ | Infrastructure/CacheKeys.cs | UpcomingConcerts preserved |
| 4.5 Index | ✅ | ConcertController.cs L44-L62 | |
| 4.6 Details | ✅ | L233-L259 | visibility check after fetch |
| 4.7 Search | ✅ + deviation | L267-L291 | OutputCache policy unattached (documented) |
| 4.8 Suggest | ✅ | L297-L319 | |
| 4.9 Skip admin GET | ✅ | L67, L116, L173 | |
| 4.10 Invalidate writes | ✅ | L92-L94, L147-L150, L196-L199 | both layers, success branches only |
| 4.11 Tickets | ✅ | TicketController.cs L36-L56 | |
| 4.12 Home + skips | ✅ + deviation | HomeController, Cart, Image | no AccountController exists |
| 4.13 Build | ✅ | live `dotnet build` clean | 0 errors / 0 new warnings |

Overall Phase 4 coverage: **100% of feasible items**. Both deviations are explicit and reasoned in the changes log.

## Recommended Next Validations

* [ ] Phase 1 — shared cache abstraction (`IGetEndpointCache`, `HybridGetEndpointCache`, `NoOpGetEndpointCache` placement and visibility).
* [ ] Phase 2 — API DI registration, `CacheKeys` extension, API `App:Cache` config.
* [ ] Phase 3 — API controller GET wrapping, write-side invalidation, `GetConcertsByIdAsync` materialization.
* [ ] Phase 5 — telemetry counters (`Relecloud.Cache` Meter), unit/integration tests in `Relecloud.Tests`.
* [ ] Phase 6 — solution-level `dotnet build` and `dotnet test` plus `App:Cache:Enabled=false` smoke parity.
* [ ] Confirm whether the unattached `Search` OutputCache policy should be removed from `Startup.AddOutputCacheServices` or attached with an explicit empty-query early-return (out-of-scope decision).

## Clarifying Questions

* None blocking validation. Optional: should the registered-but-unused `Search` policy be removed to avoid future confusion, or kept for the planned follow-up that wires it with empty-query handling?
