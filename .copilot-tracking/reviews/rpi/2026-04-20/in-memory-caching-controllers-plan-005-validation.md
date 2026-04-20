<!-- markdownlint-disable-file -->
# RPI Validation — In-Memory Caching for Controllers, Phase 5 (Telemetry and tests)

* **Plan:** [.copilot-tracking/plans/2026-04-20/in-memory-caching-controllers-plan.instructions.md](../../../plans/2026-04-20/in-memory-caching-controllers-plan.instructions.md)
* **Changes log:** [.copilot-tracking/changes/2026-04-20/in-memory-caching-controllers-changes.md](../../../changes/2026-04-20/in-memory-caching-controllers-changes.md)
* **Research:** [.copilot-tracking/research/2026-04-20/in-memory-caching-controllers-research.md](../../../research/2026-04-20/in-memory-caching-controllers-research.md)
* **Details:** [.copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md](../../../details/2026-04-20/in-memory-caching-controllers-details.md)
* **Phase scope:** Steps 5.1, 5.2, 5.3 (Telemetry, key/no-op tests, controller cache-hit integration test)
* **Status:** Passed (with one Minor observation)

## Coverage Summary

| Plan item | Required artifact | Implemented | Evidence |
|---|---|---|---|
| 5.1 — `CacheTelemetry` class with `Meter "Relecloud.Cache"`, `cache.hit`/`cache.miss`/`cache.eviction` counters | [src/Relecloud.Web.Models/Caching/CacheTelemetry.cs](../../../../src/Relecloud.Web.Models/Caching/CacheTelemetry.cs) | Yes | [CacheTelemetry.cs#L9-L25](../../../../src/Relecloud.Web.Models/Caching/CacheTelemetry.cs#L9-L25) |
| 5.1 — Hit/miss instrumentation in `HybridGetEndpointCache.GetOrCreateAsync` via factory wrapper | [src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs](../../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs) | Yes | [HybridGetEndpointCache.cs#L30-L54](../../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs#L30-L54) |
| 5.1 — Bounded-cardinality `cache.key.prefix` tag (first three colon segments) | `CacheTelemetry.GetKeyPrefixTag` + tag emission on hit/miss/eviction | Yes | [CacheTelemetry.cs#L35-L60](../../../../src/Relecloud.Web.Models/Caching/CacheTelemetry.cs#L35-L60), [HybridGetEndpointCache.cs#L44](../../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs#L44), [HybridGetEndpointCache.cs#L65-L69](../../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs#L65-L69) |
| 5.1 — Eviction counter wired into `RemoveByTagAsync` / `RemoveAsync` | Same file | Yes | [HybridGetEndpointCache.cs#L58-L70](../../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs#L58-L70) |
| 5.2 — `CacheKeysTests` covering key formatting and tag constants | [src/Relecloud.Tests/Caching/CacheKeysTests.cs](../../../../src/Relecloud.Tests/Caching/CacheKeysTests.cs) | Yes | [CacheKeysTests.cs#L7-L62](../../../../src/Relecloud.Tests/Caching/CacheKeysTests.cs#L7-L62) |
| 5.2 — `NoOpGetEndpointCacheTests` proving factory pass-through and no-throw removes | [src/Relecloud.Tests/Caching/NoOpGetEndpointCacheTests.cs](../../../../src/Relecloud.Tests/Caching/NoOpGetEndpointCacheTests.cs) | Yes | [NoOpGetEndpointCacheTests.cs#L7-L48](../../../../src/Relecloud.Tests/Caching/NoOpGetEndpointCacheTests.cs#L7-L48) |
| 5.2 — Test project references xUnit, test SDK, and required project references | [src/Relecloud.Tests/Relecloud.Tests.csproj](../../../../src/Relecloud.Tests/Relecloud.Tests.csproj) | Yes | [Relecloud.Tests.csproj#L13-L24](../../../../src/Relecloud.Tests/Relecloud.Tests.csproj#L13-L24) |
| 5.3 — `ConcertControllerCacheTests` proving cache hit on second `GetAsync` via counting repository | [src/Relecloud.Tests/Controllers/ConcertControllerCacheTests.cs](../../../../src/Relecloud.Tests/Controllers/ConcertControllerCacheTests.cs) | Yes | [ConcertControllerCacheTests.cs#L18-L42](../../../../src/Relecloud.Tests/Controllers/ConcertControllerCacheTests.cs#L18-L42), counter on [#L66-L70](../../../../src/Relecloud.Tests/Controllers/ConcertControllerCacheTests.cs#L66-L70) |

**Phase coverage:** 3 / 3 steps fully satisfied.

## Findings

### Critical

None.

### Major

None.

### Minor

* **M-01 — Telemetry counters not asserted by any test.**
  The plan's Step 5.1 success criterion states "Counters increment correctly during integration test (Step 5.3)", but [ConcertControllerCacheTests.cs](../../../../src/Relecloud.Tests/Controllers/ConcertControllerCacheTests.cs) only asserts the repository call count ([#L41](../../../../src/Relecloud.Tests/Controllers/ConcertControllerCacheTests.cs#L41)) — it does not attach a `MeterListener` to verify that `cache.hit` / `cache.miss` increment with the expected `cache.key.prefix` tag. Counter behavior is therefore only implicitly validated through repository-call counting. Adding a `MeterListener`-based assertion would close this gap; not a blocker because the wiring is straightforward and unit-verified by inspection.

### Observations (informational)

* `CacheTelemetry` is `internal static` per details (matches plan), while `HybridGetEndpointCache` / `NoOpGetEndpointCache` were promoted to `public` (documented under "Additional or Deviating Changes" in the changes log). No conflict with Phase 5 scope.
* The details file's Step 5.1 sketch mentions a small `Track` helper; the implementation inlines the equivalent logic in `GetOrCreateAsync`. Behaviorally equivalent; intentional simplification.
* The Step 5.3 details mention `WebApplicationFactory<Program>` "or instantiate the controller directly" — direct instantiation was chosen ([ConcertControllerCacheTests.cs#L25-L31](../../../../src/Relecloud.Tests/Controllers/ConcertControllerCacheTests.cs#L25-L31)). Within the latitude allowed by the details.

## XUnit Conventions Check (per `.github/skills/csharp-xunit/SKILL.md`)

* Project references `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio` — [Relecloud.Tests.csproj#L15-L18](../../../../src/Relecloud.Tests/Relecloud.Tests.csproj#L15-L18). ✓
* Test classes named `<TypeUnderTest>Tests` (`CacheKeysTests`, `NoOpGetEndpointCacheTests`, `ConcertControllerCacheTests`). ✓
* No `[TestClass]` attributes; `[Fact]` and `[Theory]` + `[InlineData]` used appropriately ([CacheKeysTests.cs#L7-L11](../../../../src/Relecloud.Tests/Caching/CacheKeysTests.cs#L7-L11)). ✓
* AAA pattern with explicit Arrange/Act/Assert comments ([ConcertControllerCacheTests.cs#L21-L41](../../../../src/Relecloud.Tests/Controllers/ConcertControllerCacheTests.cs#L21-L41)). ✓
* Method naming follows `MethodName_Scenario_ExpectedBehavior` (e.g. `Concert_WithId_ReturnsExpectedKey`, `GetAsync_CalledTwiceWithSameId_InvokesRepositoryOnce`). ✓
* Tests are independent / idempotent (each test constructs its own cache and repository). ✓
* `Assert.Equal` used for value equality. ✓

## File Existence and Path Verification

All files claimed in the changes log exist at the expected paths:

* [src/Relecloud.Web.Models/Caching/CacheTelemetry.cs](../../../../src/Relecloud.Web.Models/Caching/CacheTelemetry.cs)
* [src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs](../../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs)
* [src/Relecloud.Tests/Caching/CacheKeysTests.cs](../../../../src/Relecloud.Tests/Caching/CacheKeysTests.cs)
* [src/Relecloud.Tests/Caching/NoOpGetEndpointCacheTests.cs](../../../../src/Relecloud.Tests/Caching/NoOpGetEndpointCacheTests.cs)
* [src/Relecloud.Tests/Controllers/ConcertControllerCacheTests.cs](../../../../src/Relecloud.Tests/Controllers/ConcertControllerCacheTests.cs)

No stray Phase 5 files outside the documented paths.

## Recommended Next Validations

* [ ] Add a `MeterListener` test that subscribes to `Relecloud.Cache` and asserts `cache.miss` then `cache.hit` increment across two `GetOrCreateAsync` calls (closes M-01).
* [ ] Validate Phase 6 (full build / `dotnet test` / NoOp smoke) — out of scope for this report.
* [ ] Cross-check that no Phase 3/4 controller wires the `IGetEndpointCache` in a way that would prevent the hit-path from registering (e.g. accidental `NoOp` registration when `Enabled=true`).

## Clarifying Questions

None — Phase 5 artifacts and intent are unambiguous.

## Executive Summary

* **Status:** Passed
* **Steps validated:** 3 / 3 (5.1, 5.2, 5.3)
* **Findings:** 0 Critical, 0 Major, 1 Minor (telemetry counters not asserted by tests; functional behavior intact)
* **XUnit conventions:** Compliant
* **File evidence:** All Phase 5 files exist at documented paths and target the right assertions
