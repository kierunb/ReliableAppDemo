# Contributing to Relecloud

## Prerequisites

- [.NET SDK 8.0.100+](https://dotnet.microsoft.com/download) (pinned in `src/global.json`, `rollForward: latestFeature`)
- [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) (for Azure deployments)
- [Azure Developer CLI (`azd`)](https://learn.microsoft.com/azure/developer/azure-developer-cli/) (for `azd provision` / `azd deploy`)

See [prerequisites.md](prerequisites.md) for the full list and [developer-experience.md](developer-experience.md) for local setup, user secrets, and auth configuration.

## Build & Test

```bash
dotnet build src/Relecloud.Web.CallCenter/Relecloud.Web.CallCenter.csproj
dotnet build src/Relecloud.Web.CallCenter.Api/Relecloud.Web.CallCenter.Api.csproj
dotnet test  src/Relecloud.Tests/Relecloud.Tests.csproj
```

Hot-reload: `dotnet watch run --project src/Relecloud.Web.CallCenter/Relecloud.Web.CallCenter.csproj`

## Architecture at a Glance

| Project | Role |
|---------|------|
| `Relecloud.Web.CallCenter` | MVC frontend (.NET 8.0) |
| `Relecloud.Web.CallCenter.Api` | REST API backend (.NET 8.0) |
| `Relecloud.Web.Models` | Shared entities, DTOs, interfaces (.NET 8.0) |
| `Relecloud.Tests` | XUnit tests |

Frontend calls the API via `HttpClient` with Polly retry + circuit breaker. See [docs/Architecture.md](docs/Architecture.md) for full details.

## Coding Conventions

**Service registration** — Every service uses the conditional mock/real pattern. If the Azure connection string is configured, register the real implementation; otherwise, register a mock. Always create both.

```csharp
if (string.IsNullOrWhiteSpace(baseUri))
    services.AddScoped<IMyService, MockMyService>();
else
    services.AddHttpClient<IMyService, RelecloudApiMyService>(...)
        .AddPolicyHandler(GetRetryPolicy())
        .AddPolicyHandler(GetCircuitBreakerPolicy());
```

**Naming** — Interfaces: `I{Domain}Service`. HTTP implementations: `RelecloudApi{Name}Service`. Azure SDK implementations: `Azure{Name}Service`. Mocks: `Mock{Name}Service`.

**Result wrappers** — Write operations return `CreateResult`, `UpdateResult`, or `DeleteResult` (in `Relecloud.Web.Models`). Never return raw entities or throw for expected failures.

**Audit fields** — Entities include `CreatedOn`, `CreatedBy`, `UpdatedOn`, `UpdatedBy`, tracked automatically by `ConcertDataContext`.

**Configuration keys** — Hierarchical with `:` separator: `App:RelecloudApi:BaseUri`, `Api:MicrosoftEntraId:ClientId`.

## Folder Structure

```
Controllers/        # MVC or API endpoint handlers
Services/           # Business logic grouped by domain
  MockServices/     # Mock implementations for local dev
Infrastructure/     # Cross-cutting: middleware, roles, cache keys, extensions
ViewModels/         # View DTOs (frontend only)
Views/              # Razor views (frontend only)
```

## Database

EF Core with SQL Server. Migrations live in `Relecloud.Web.CallCenter.Api/Migrations/`. Connection uses retry policy (5 retries, 3s delay).

## Key References

| Topic | File |
|-------|------|
| Local dev setup & auth | [developer-experience.md](developer-experience.md) |
| Troubleshooting | [troubleshooting.md](troubleshooting.md) |
| Known issues | [known-issues.md](known-issues.md) |
| Production deployment | [prod-deployment.md](prod-deployment.md) |
| Full architecture | [docs/Architecture.md](docs/Architecture.md) |
| Product features | [docs/PRODUCT.md](docs/PRODUCT.md) |
