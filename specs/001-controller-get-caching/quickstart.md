# Quickstart: In-Memory Caching for Controller GET Methods

**Purpose**: Verify the caching feature is working after implementation.

## Prerequisites

- .NET SDK 8.0.100+ installed (check: `dotnet --version`)
- Repository cloned and on branch `001-controller-get-caching`
- No Azure infrastructure required (caching works with in-memory fallback)

## Steps

### 1. Build

```bash
dotnet build src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj
dotnet build src/Relecloud.Web.CallCenter/Relecloud.Web.CallCenter.csproj
```

Both should complete with zero warnings.

### 2. Run tests

```bash
dotnet test src/Relecloud.Tests/Relecloud.Tests.csproj
```

All tests should pass, including new `HybridCacheRepositoryTests`.

### 3. Run the API locally

```bash
dotnet run --project src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj
```

### 4. Verify caching behavior

Open a second terminal and request upcoming concerts twice:

```bash
# First request — cache miss (populates cache)
curl -s https://localhost:5001/api/Concert/GetUpcomingConcerts | jq length

# Second request — cache hit (served from in-memory cache)
curl -s https://localhost:5001/api/Concert/GetUpcomingConcerts | jq length
```

Check the API console/log output for lines containing `Cache hit` or `Cache miss`:

```
dbug: Relecloud.Web.Api.Services.SqlDatabaseConcertRepository.SqlDatabaseConcertRepository[0]
      Cache miss for key concert:upcoming:10
dbug: Relecloud.Web.Api.Services.SqlDatabaseConcertRepository.SqlDatabaseConcertRepository[0]
      Cache hit for key concert:upcoming:10
```

### 5. Verify invalidation

If Swagger is enabled in development, use it to create or update a concert, then re-request upcoming concerts. The response should reflect the change (cache was invalidated).

## Success Criteria Checklist

- [ ] **SC-001**: Second request is measurably faster (cache hit vs miss)
- [ ] **SC-002**: After a write operation, next GET returns fresh data
- [ ] **SC-003**: Memory usage stays within 20% of baseline
- [ ] **SC-004**: Every cacheable GET emits a cache hit/miss log line
- [ ] **SC-005**: All existing + new tests pass
