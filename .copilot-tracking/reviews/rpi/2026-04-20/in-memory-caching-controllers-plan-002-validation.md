<!-- markdownlint-disable-file -->
# RPI Validation — In-Memory Caching for Controller GET Methods (Phase 2)

* **Plan**: [.copilot-tracking/plans/2026-04-20/in-memory-caching-controllers-plan.instructions.md](../../../plans/2026-04-20/in-memory-caching-controllers-plan.instructions.md)
* **Changes log**: [.copilot-tracking/changes/2026-04-20/in-memory-caching-controllers-changes.md](../../../changes/2026-04-20/in-memory-caching-controllers-changes.md)
* **Details**: [.copilot-tracking/details/2026-04-20/in-memory-caching-controllers-details.md](../../../details/2026-04-20/in-memory-caching-controllers-details.md)
* **Research**: [.copilot-tracking/research/2026-04-20/in-memory-caching-controllers-research.md](../../../research/2026-04-20/in-memory-caching-controllers-research.md)
* **Phase scope**: Phase 2 — API project — DI registration and cache keys (Steps 2.1–2.5)
* **Validation date**: 2026-04-20
* **Validation status**: **Passed**

## Executive Summary

All five Phase 2 steps are implemented and the artifacts on disk match the plan, details, and changes log. Package reference, conditional DI registration via `App:Cache:Enabled`, versioned `CacheKeys` helpers/tags, and configuration blocks are present in both `appsettings.json` and `appsettings.Development.json`. The build-validation step is corroborated by the changes log (`dotnet build src/Relecloud.sln` reported success).

**Finding counts**: Critical 0 · Major 0 · Minor 0 · Info 2

## Coverage Matrix — Phase 2

| Step | Requirement | Evidence | Status |
|------|-------------|----------|--------|
| 2.1 | Add `Microsoft.Extensions.Caching.Hybrid` PackageReference to API csproj | [src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj#L31](../../../../src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj#L31) — `<PackageReference Include="Microsoft.Extensions.Caching.Hybrid" Version="9.0.*" />` | Met |
| 2.2 | Add private `AddGetEndpointCache(IServiceCollection)` and call it from `ConfigureServices` | Method defined at [src/Relecloud.Web.CallCenter.Api/Startup.cs#L162-L184](../../../../src/Relecloud.Web.CallCenter.Api/Startup.cs#L162-L184); call site at [src/Relecloud.Web.CallCenter.Api/Startup.cs#L58](../../../../src/Relecloud.Web.CallCenter.Api/Startup.cs#L58) (after `AddTicketImageService(services);` at L57) | Met |
| 2.2 | Conditional registration toggled by `App:Cache:Enabled` (default `true`); `HybridCache` + `HybridGetEndpointCache` when enabled, `NoOpGetEndpointCache` when disabled; `MemoryCache.SizeLimit = 50_000`; default `Expiration` / `LocalCacheExpiration` = 10 min | [src/Relecloud.Web.CallCenter.Api/Startup.cs#L164-L183](../../../../src/Relecloud.Web.CallCenter.Api/Startup.cs#L164-L183) — exact body matches details (modulo `#pragma` noted in Info-1) | Met |
| 2.2 | Required `using` directives present (`Microsoft.Extensions.Caching.Hybrid`, `Relecloud.Web.Models.Caching`) | [src/Relecloud.Web.CallCenter.Api/Startup.cs#L7](../../../../src/Relecloud.Web.CallCenter.Api/Startup.cs#L7), [src/Relecloud.Web.CallCenter.Api/Startup.cs#L16](../../../../src/Relecloud.Web.CallCenter.Api/Startup.cs#L16) | Met |
| 2.3 | Preserve existing `UpcomingConcerts` and `ConcertIdServiceMap` constants | [src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs#L8-L9](../../../../src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs#L8-L9) | Met |
| 2.3 | Add `Version = "v1"` constant | [src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs#L5](../../../../src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs#L5) | Met |
| 2.3 | Add tag constants/helpers: `ConcertsTag`, `ConcertTag(id)`, `TicketsTag(userId)`, `TicketTag(id)`, `UserTag(id)` | [src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs#L12-L16](../../../../src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs#L12-L16) | Met |
| 2.3 | Add versioned key helpers: `Concert`, `ConcertsByIds`, `Ticket`, `Tickets`, `User` | [src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs#L19-L23](../../../../src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs#L19-L23) | Met |
| 2.4 | `App:Cache` block in production appsettings | [src/Relecloud.Web.CallCenter.Api/appsettings.json#L12-L17](../../../../src/Relecloud.Web.CallCenter.Api/appsettings.json#L12-L17) — `Enabled: true`, `DefaultAbsoluteExpirationMinutes: 10` | Met |
| 2.4 | `App:Cache` block in development appsettings (default `true`) | [src/Relecloud.Web.CallCenter.Api/appsettings.Development.json#L8-L13](../../../../src/Relecloud.Web.CallCenter.Api/appsettings.Development.json#L8-L13) — `Enabled: true`, `DefaultAbsoluteExpirationMinutes: 10` | Met |
| 2.5 | Run `buildapi` task to validate API compiles | Changes log "Validation" section: `dotnet build src/Relecloud.sln` — success, 0 errors (1 pre-existing unrelated `ASPDEPR007` warning) | Met (per changes log) |

## Findings

### Critical

None.

### Major

None.

### Minor

None.

### Info

* **Info-1 — `#pragma warning disable EXTEXP0018` around `AddHybridCache`** ([src/Relecloud.Web.CallCenter.Api/Startup.cs#L166](../../../../src/Relecloud.Web.CallCenter.Api/Startup.cs#L166), [src/Relecloud.Web.CallCenter.Api/Startup.cs#L174](../../../../src/Relecloud.Web.CallCenter.Api/Startup.cs#L174)). The details body in Step 2.2 does not show this pragma. The suppression is appropriate because `HybridCache` is shipped as an experimental API in `Microsoft.Extensions.Caching.Hybrid` 9.0.x and would otherwise fail the build. This is a benign deviation from the specification text; not listed in the changes log "Additional or Deviating Changes" section, but does not affect functionality.
* **Info-2 — Extra `Suggest(string normQ)` key helper present in `CacheKeys.cs`** ([src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs#L24](../../../../src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs#L24)). Not listed in the Step 2.3 specification, but explicitly required by Step 3.10 ("Also add `Suggest(string normQ)` helper to `CacheKeys.cs` (Step 2.3)"). Belongs to Phase 3 scope; presence here is correct and consistent with the cross-phase note in details.

## Cross-Reference Verification

* **Conditional Mock↔Real DI pattern** (Derived Objective #1, copilot-instructions.md "Conditional service registration"): correctly mirrored — `App:Cache:Enabled` flag drives selection between `HybridGetEndpointCache` and `NoOpGetEndpointCache` registered as singletons. Pattern matches `AddDistributedSession` precedent at [src/Relecloud.Web.CallCenter.Api/Startup.cs#L132-L145](../../../../src/Relecloud.Web.CallCenter.Api/Startup.cs#L132-L145).
* **`UpcomingConcerts` preservation** (DD-01 / DR-05): existing constant retained at [src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs#L8](../../../../src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs#L8); no double-cache risk introduced at this phase.
* **Configuration key naming** (`App:Cache:Enabled`, `App:Cache:DefaultAbsoluteExpirationMinutes`): matches hierarchical `:` convention from copilot-instructions.md.
* **Changes log entries** for the four Phase 2 files all map 1:1 to verified disk artifacts above.

## Files Inspected

* [src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj](../../../../src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj)
* [src/Relecloud.Web.CallCenter.Api/Startup.cs](../../../../src/Relecloud.Web.CallCenter.Api/Startup.cs)
* [src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs](../../../../src/Relecloud.Web.CallCenter.Api/Infrastructure/CacheKeys.cs)
* [src/Relecloud.Web.CallCenter.Api/appsettings.json](../../../../src/Relecloud.Web.CallCenter.Api/appsettings.json)
* [src/Relecloud.Web.CallCenter.Api/appsettings.Development.json](../../../../src/Relecloud.Web.CallCenter.Api/appsettings.Development.json)

## Recommended Next Validations (not performed in this session)

* [ ] Phase 1 — Shared cache abstraction in `Relecloud.Web.Models` (interface, hybrid impl, no-op impl, telemetry seam).
* [ ] Phase 3 — API controllers (GET wrapping, write-side tag invalidation, materialization of `IAsyncEnumerable`).
* [ ] Phase 4 — Frontend project DI, OutputCache policies, and GET wrapping.
* [ ] Phase 5 — Telemetry counters and XUnit tests (`CacheKeysTests`, `NoOpGetEndpointCacheTests`, `ConcertControllerCacheTests`).
* [ ] Phase 6 — Full solution build, full test run, and `App:Cache:Enabled=false` smoke test.
* [ ] Re-execute `buildapi` task locally to independently confirm Step 2.5 (currently relying on changes-log assertion).

## Clarifying Questions

None — all Phase 2 requirements were resolvable from the workspace artifacts.
