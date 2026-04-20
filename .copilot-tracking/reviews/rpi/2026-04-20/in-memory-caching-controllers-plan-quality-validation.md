<!-- markdownlint-disable-file -->
# Implementation Quality Findings — In-Memory Caching for Controller GET Methods

Performed inline by the Task Reviewer (the `Implementation Validator` subagent had no file tools in this session and could not execute).

## Summary

| Severity  | Count |
|-----------|-------|
| Critical  | 0     |
| Major     | 2     |
| Minor     | 4     |
| Info      | 3     |

## Findings

### Caching correctness

#### MAJOR — Q-01 — Mutation of cached `Concert` after retrieval is racy with HybridCache L1

[src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs#L45-L57](../../../src/Relecloud.Web.CallCenter.Api/Controllers/ConcertController.cs#L45-L57)

```csharp
var concert = await this.cache.GetOrCreateAsync<Concert?>(
    CacheKeys.Concert(id), …);
…
concert.NumberOfTicketsForSale = await CountAvailableTicketsAsync(concert.Id);
return Ok(concert);
```

Evidence:

- `HybridCache` with the in-memory L1 backed by `IMemoryCache` returns the **same object reference** to every concurrent caller (no per-call deserialization clone for L1). Mutating `NumberOfTicketsForSale` on the cached instance:
  1. Causes a data race with concurrent reads/writes of the same field.
  2. Means the *first* request after a refresh writes the value that subsequent requests then either re-overwrite or race against — the value seen by callers is non-deterministic.
- The intent (per research §"GET Endpoint Inventory" and Step 3.1) was to "cache the static fields only or use a short TTL and re-read availability after the cache hit". The current code re-reads availability but writes it back into the shared cached graph.

Recommendation:

- Project the cached value onto a fresh `Concert` (or DTO) before mutation, or store an immutable record and combine it with live availability into a separate response object. Marking the type with `[ImmutableObject(true)]` would also let HybridCache enforce the contract.

#### MINOR — Q-02 — `Search` OutputCache policy registered but never attached

Documented deviation. Risk: dead policy that gives a false impression of coverage and may cache empty-query searches once attached. Recommend either removing the policy or wiring it with explicit empty-query early return.

### Architecture / DI

#### MAJOR — Q-03 — `IGetEndpointCache.GetOrCreateAsync` signature deviates from the research / details (and is not in the changes log)

[src/Relecloud.Web.Models/Caching/IGetEndpointCache.cs#L26-L31](../../../src/Relecloud.Web.Models/Caching/IGetEndpointCache.cs#L26-L31)

- `absoluteExpiration` widened to `TimeSpan?` defaulting to `null`. When callers omit it, the implementation silently falls through to `HybridCache.DefaultEntryOptions` (10 min) — a hidden default that obscures per-endpoint TTL choices documented in research.
- `tags` widened from `IReadOnlyCollection<string>?` to `IEnumerable<string>?`. `HybridCache` may enumerate tags more than once internally; passing a single-shot enumerator (LINQ projection) would either misbehave or allocate. All current call sites pass arrays, so the issue is latent.

Recommendation: tighten back to `IReadOnlyCollection<string>?`; either keep `absoluteExpiration` required or document the fallback behavior in the XML doc.

### Telemetry / Observability

#### MINOR — Q-04 — No `MeterListener`-based test asserts `cache.hit` / `cache.miss` increments

The integration test asserts repository call counts but never observes the `Relecloud.Cache` meter. Add a `MeterListener` test to lock in the telemetry contract.

### Conventions

#### MINOR — Q-05 — Undocumented suppression of `EXTEXP0018`

[Startup.cs#L165-L177](../../../src/Relecloud.Web.CallCenter.Api/Startup.cs#L165-L177) and [HybridGetEndpointCache.cs#L5](../../../src/Relecloud.Web.Models/Caching/HybridGetEndpointCache.cs#L5).

The pragma is required for the experimental `HybridCache` API, but the suppression is not called out in the changes log "Additional or Deviating Changes" section. Add a short note for auditors.

#### MINOR — Q-06 — `Relecloud.Tests` retargeted to `net8.0-windows` reduces test portability

Documented deviation. The retarget was forced by referencing the API project (`net8.0-windows`). Not blocking, but flag for cross-platform CI considerations.

### Documentation traceability

#### MINOR — Q-07 — Plan checklist line references for Phase 6 (and several earlier steps) point past the end of the details file

The details file ends at line 433; checklist references (e.g., 744–776) don't resolve. Documentation hygiene only — no code impact. Update or trim the plan references.

### Security (informational)

- INFO — `TicketController.GetAsync(int id)` and `TicketController.GetAllTicketsAsync` return another user's data if a user knows the id. This is **pre-existing** behavior (no ownership check exists in the controller without caching either) and is not introduced by this change. Note for backlog rather than blocking.
- INFO — Cache keys never contain raw user input from `Search`/`Suggest` without normalization (`Trim().ToLowerInvariant()`); no injection or PII exposure risk identified.
- INFO — `App:Cache:Enabled` defaults to `true`; safe default given the conditional Mock↔Real DI pattern and the no-op fallback.
