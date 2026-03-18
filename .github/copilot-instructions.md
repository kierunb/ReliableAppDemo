# Project Guidelines — Relecloud Reliable Web App

* [Product Vision and Goals](../docs/PRODUCT.md): Understand the high-level vision and objectives of the product to ensure alignment with business goals.
* [System Architecture and Design Principles](../docs/ARCHITECTURE.md): Overall system architecture, design patterns, and design principles that guide the development process.
* [Contributing Guidelines](../CONTRIBUTING.md): Overview of the project's contributing guidelines and collaboration practices.

## Overview

Concert ticketing application implementing the [Azure Reliable Web App pattern](https://learn.microsoft.com/azure/architecture/web-apps/guides/reliable-web-app/dotnet/plan-implementation). Two-tier architecture: MVC frontend (`Relecloud.Web.CallCenter`) calling a REST API backend (`Relecloud.Web.CallCenter.Api`) with shared models (`Relecloud.Web.Models`).

## Architecture

```
┌──────────────────┐     HTTP/Polly      ┌──────────────────────┐
│  Web.CallCenter   │ ──────────────────► │  Web.CallCenter.Api  │
│  (MVC frontend)   │  retry + circuit    │  (REST API backend)  │
│  .NET 8.0         │  breaker            │  .NET 8.0            │
└──────────────────┘                      └──────────┬───────────┘
                                                     │
                                          ┌──────────┴───────────┐
                                          │  Relecloud.Web.Models │
                                          │  (shared, .NET 8.0)   │
                                          └────────────────────────┘
```

**Key boundaries:**
- Frontend → API communication via `HttpClient` with Polly resilience policies (retry with jitter, circuit breaker)
- API owns the database, search index, and blob storage
- Auth via Microsoft Entra ID (`Microsoft.Identity.Web`)
- Azure Front Door sits in front for global traffic management

## Build and Test

```bash
# Build
dotnet build src/Relecloud.Web.CallCenter/Relecloud.Web.CallCenter.csproj
dotnet build src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj

# Test (XUnit)
dotnet test src/Relecloud.Tests/Relecloud.Tests.csproj

# Run with hot-reload
dotnet watch run --project src/Relecloud.Web.CallCenter/Relecloud.Web.CallCenter.csproj

# Infrastructure (Azure Developer CLI)
azd provision
azd deploy
```

SDK pinned via `src/global.json` to 8.0.100 with `rollForward: latestFeature`.

## Conventions

### Conditional service registration (Mock ↔ Azure)

All services follow a pattern: if an Azure connection string/URI is configured, use the real implementation; otherwise, register a mock. This enables local development without Azure infrastructure.

```csharp
if (string.IsNullOrWhiteSpace(baseUri))
    services.AddScoped<IConcertSearchService, MockConcertSearchService>();
else
    services.AddHttpClient<IConcertSearchService, RelecloudApiConcertSearchService>()
        .AddPolicyHandler(GetRetryPolicy())
        .AddPolicyHandler(GetCircuitBreakerPolicy());
```

When adding a new service, follow this pattern: define the interface, create both a real and a mock implementation, and register conditionally in `Startup.ConfigureServices()`.

### Service naming

- Interfaces: `I{Domain}Service` (e.g., `IConcertRepository`, `ITicketPurchaseService`)
- Azure/HTTP implementations: `RelecloudApi{Name}Service` or `Azure{Name}Service`
- Mocks: `Mock{Name}Service`

### Configuration keys

Hierarchical with `:` separator:
- `App:RelecloudApi:BaseUri`, `App:SqlDatabase:ConnectionString`
- `Api:MicrosoftEntraId:ClientId`

### Result wrapper pattern

All write operations return typed result objects: `CreateResult`, `UpdateResult`, `DeleteResult` (in `Relecloud.Web.Models`). Use these instead of raw entities or exceptions for operation outcomes.

### Audit fields

Entities have `CreatedOn`, `CreatedBy`, `UpdatedOn`, `UpdatedBy` — tracked automatically in `ConcertDataContext`.

### Database

EF Core with SQL Server. Connection uses retry policy (5 retries, 3s delay). Migrations live in `Relecloud.Web.CallCenter.Api/Migrations/`.

### Folder structure per project

```
Controllers/          # MVC or API endpoint handlers
Services/             # Business logic grouped by domain
  MockServices/       # Development/test implementations
Infrastructure/       # Cross-cutting (middleware, roles, cache keys, extensions)
ViewModels/           # DTOs for views (frontend only)
Views/                # Razor views (frontend only)
```

## Key files

| Purpose | Path |
|---------|------|
| Frontend startup/DI | `src/Relecloud.Web.CallCenter/Startup.cs` |
| API startup/DI | `src/Relecloud.Web.CallCenter.Api/Startup.cs` |
| Shared Azure extensions | `src/Relecloud.Web.CallCenter.Api/AzureExtensions.cs` |
| DB context + migrations | `src/Relecloud.Web.CallCenter.Api/Services/SqlDatabaseConcertRepository/` |
| Domain models | `src/Relecloud.Web.Models/ConcertContext/` |
| Infrastructure-as-code | `infra/main.bicep` |

## Documentation

Detailed guides live in the repo root — link to them, don't duplicate:
- [developer-experience.md](../developer-experience.md) — local dev setup, user secrets, auth
- [prerequisites.md](../prerequisites.md) — required tools (.NET SDK, Azure CLI, Docker)
- [troubleshooting.md](../troubleshooting.md) — common deployment errors
- [known-issues.md](../known-issues.md) — multi-region data consistency, deprecated features
- [prod-deployment.md](../prod-deployment.md) — hub-and-spoke production architecture

## Existing instruction files

Domain-specific guidelines are in `.github/instructions/` and activate automatically by file pattern:
- `aspnet-rest-apis.instructions.md` — REST API design (`**/*.cs`, `**/*.json`)
- `csharp.instructions.md` — C# style and conventions (`**/*.cs`)
- `dotnet-architecture-good-practices.instructions.md` — DDD/SOLID (`**/*.cs`, `**/*.csproj`)
