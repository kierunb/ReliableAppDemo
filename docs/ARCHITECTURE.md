# Relecloud Application Architecture

Two-tier architecture: MVC frontend calling a REST API backend with shared models. 
Deployed as a **multi-region hub-and-spoke** topology on Azure with private endpoints, Azure Front Door + WAF, and full network isolation.

## System Overview

```
                        ┌──────────────────────┐
                        │   Azure Front Door    │
                        │   (Global LB + WAF)   │
                        └──────────┬───────────┘
                                   │
                        ┌──────────▼───────────┐         ┌──────────────────────────┐
                        │  Relecloud.Web        │  HTTP   │  Relecloud.Web           │
                        │  .CallCenter          │────────►│  .CallCenter.Api         │
                        │  (MVC Frontend)       │  Polly  │  (REST API Backend)      │
                        │  .NET 8.0             │         │  .NET 8.0                │
                        └──────────────────────┘         └──────────┬───────────────┘
                                                                    │
                                   ┌────────────────────────────────┼────────────────────────┐
                                   │                                │                        │
                          ┌────────▼────────┐            ┌──────────▼──────────┐   ┌────────▼────────┐
                          │  SQL Server     │            │  Azure Blob Storage │   │  Azure Cognitive│
                          │  (EF Core)      │            │  (Ticket Images)    │   │  Search         │
                          └─────────────────┘            └─────────────────────┘   └─────────────────┘
```

### Projects

| Project | Framework | Role |
|---------|-----------|------|
| `Relecloud.Web.CallCenter` | .NET 8.0 | MVC frontend — Call Center UI for managing concerts and purchasing tickets |
| `Relecloud.Web.CallCenter.Api` | .NET 8.0 (windows) | REST API backend — owns database, search index, blob storage |
| `Relecloud.Web.Models` | .NET 8.0 | Shared domain entities, DTOs, service interfaces (no external dependencies) |
| `Relecloud.Tests` | .NET 8.0 | XUnit test suite |

### Key Boundaries

- **Frontend → API**: All communication via `HttpClient` with Polly resilience policies (retry with jitter, circuit breaker)
- **API owns all data stores**: SQL Server, Azure Cognitive Search, Azure Blob Storage
- **Authentication**: Microsoft Entra ID via `Microsoft.Identity.Web`; API requires bearer tokens
- **Azure Front Door**: Global traffic management, WAF, host name preservation

---

## Deployment Topology (Azure)

The production deployment follows a **multi-region hub-and-spoke** network architecture for high availability, security, and compliance.

### Traffic Flow

```
                          ┌────────────┐
               ┌──────────┤  Entra ID  │
               │ (auth)   └────────────┘
               │
         ┌─────▼─────┐        ┌─────┐
         │  Browser   │───────►│ DNS │
         └─────┬──────┘        └──┬──┘
               │                  │
               └──────┬───────────┘
                      ▼
              ┌───────────────┐
              │  Front Door   │
              │  + WAF        │
              └───┬───────┬───┘
                  │       │
         ┌────────▼──┐ ┌──▼────────┐
         │  Primary  │ │ Secondary │
         │  Region   │ │  Region   │
         └───────────┘ └───────────┘
```

1. **Browser** authenticates against **Microsoft Entra ID** via OpenID Connect
2. **DNS** resolves to **Azure Front Door** (global load balancer + Web Application Firewall)
3. Front Door routes traffic to the **primary region**; fails over to the **secondary region** if the primary is unhealthy

### Regional Spoke Network (per region)

Each region deploys an identical spoke virtual network with the following subnet layout:

| Subnet | Purpose |
|--------|---------|
| Other private endpoints subnet | Private endpoints for Azure App Configuration, Azure Cognitive Search |
| DevOps subnet | Build agents, deployment infrastructure |
| Backend app integration subnet | VNet integration for the backend App Service (API) |
| Frontend app integration subnet | VNet integration for the frontend App Service (MVC) |
| Backend app private endpoint subnet | Private endpoint for the backend App Service |
| Frontend app private endpoint subnet | Private endpoint for the frontend App Service |

Each spoke contains **two App Service web apps**:

- **App Service web app (frontend)** — `Relecloud.Web.CallCenter` (MVC)
- **App Service web app (backend)** — `Relecloud.Web.CallCenter.Api` (REST API)

### Private Endpoint Connected Services (per region)

Each region has its own set of PaaS services accessed exclusively via **private endpoints** (no public internet exposure):

| Service | Purpose |
|---------|---------|
| **Azure App Configuration** | Centralized configuration + feature flags, dynamic refresh |
| **SQL Database** | EF Core data store (concerts, tickets, customers, users) |
| **Azure Cache for Redis** | Distributed cache (session, token cache, concert cache) |
| **Azure Storage** | Blob storage for ticket images |

### Hub Network (shared)

A central hub virtual network **peered** to both regional spokes provides shared security and management services:

| Resource | Subnet / Location | Purpose |
|----------|-------------------|---------|
| **Azure Firewall** | Azure Firewall subnet | Centralized egress filtering, network rules |
| **Azure Bastion** | Azure Bastion subnet | Secure RDP/SSH access to VMs without public IPs |
| **Key Vault** | Key Vault private endpoint subnet | Secrets, certificates, encryption keys |

### Shared Global Services

These services are not tied to a specific VNet but support the entire deployment:

| Service | Purpose |
|---------|---------|
| **Azure Front Door + WAF** | Global HTTP load balancing, SSL termination, web application firewall |
| **Private DNS Zones** | Name resolution for private endpoints across VNets |
| **Log Analytics workspace** | Centralized log aggregation and querying (Kusto) |
| **Application Insights** | APM telemetry, distributed tracing, live metrics |
| **Key Vault** | Secrets management, referenced from App Configuration |

### Network Peering

```
Spoke VNet 1 (Primary)  ◄──── peered ────►  Hub VNet  ◄──── peered ────►  Spoke VNet 2 (Secondary)
```

- Spoke-to-hub peering enables all spoke resources to route through Hub Azure Firewall for egress
- Hub hosts shared DNS and security infrastructure
- Private DNS Zones resolve `*.privatelink.*` names for all private endpoints across peered VNets

### IaC Modules Mapping

| Bicep Module | Topology Component |
|--------------|--------------------|
| `modules/shared-frontdoor.bicep` | Azure Front Door + WAF |
| `modules/hub-network.bicep` | Hub VNet, Firewall, Bastion |
| `modules/spoke-network.bicep` | Spoke VNet per region, subnets |
| `modules/peer-networks.bicep` | Hub ↔ Spoke VNet peering |
| `modules/private-dns-zones.bicep` | Private DNS Zones for all PaaS services |
| `modules/application-appservice.bicep` | App Service plans, frontend + backend web apps |
| `modules/application-resources.bicep` | SQL, Redis, Storage, Search per region |
| `modules/azure-monitor.bicep` | Log Analytics, Application Insights |
| `modules/grant-secret-user.bicep` | Key Vault access policies for managed identities |

---

## Authentication & Authorization

### Frontend (MVC)

Configured in `Startup.AddMicrosoftEntraIdServices()`:

- **OpenID Connect** via `Microsoft.Identity.Web` (`AddMicrosoftIdentityWebAppAuthentication`)
- **Token acquisition** for downstream API calls (`EnableTokenAcquisitionToCallDownstreamApi`)
- **Token cache**: Azure Redis (production) or in-memory (local dev)
- **Authorization policy**: `Roles.Administrator` — required for concert CRUD operations
- **User sync**: `OnTokenValidated` event creates/updates user record in the database

Configuration keys:
- `MicrosoftEntraId:ClientId`, `MicrosoftEntraId:TenantId`, `MicrosoftEntraId:ClientSecret`
- `App:RelecloudApi:AttendeeScope` — scope for API access tokens

### API

- **Bearer token** authentication via `AddMicrosoftIdentityWebApiAuthentication`
- Configuration key: `Api:MicrosoftEntraId:ClientId`, `Api:MicrosoftEntraId:TenantId`

### Azure Credential Strategy (`AzureExtensions.cs`)

The `App:AzureCredentialType` setting selects the credential used for all Azure SDK clients:

| Value | Credential Type | Use Case |
|-------|----------------|----------|
| `AzureCLI` | `AzureCliCredential` | Local dev with `az login` |
| `Environment` | `EnvironmentCredential` | CI/CD pipelines |
| `ManagedIdentity` | `ManagedIdentityCredential` | Azure App Service (production) |
| `VisualStudio` | `VisualStudioCredential` | Local dev in VS |
| `VisualStudioCode` | `VisualStudioCodeCredential` | Local dev in VS Code |
| _(default)_ | `DefaultAzureCredential` | Automatic chain |

---

## Resilience Patterns

### Retry Policy (Frontend → API)

```
Polly WaitAndRetryAsync
├── Handles: Transient HTTP errors (5xx, 408)
├── Retries: 3
├── Backoff: Decorrelated jitter starting at 500ms
└── Source: Polly.Contrib.WaitAndRetry
```

### Circuit Breaker Policy (Frontend → API)

```
Polly CircuitBreakerAsync
├── Handles: Transient errors + HTTP 404
├── Opens after: 5 consecutive failures
├── Break duration: 30 seconds
└── Effect: Fast-fail without hitting API
```

### Database Retry (API → SQL Server)

```
EF Core SqlServerRetryingExecutionStrategy
├── Retries: 5
├── Delay: 3 seconds
└── Configured in: UseSqlServer() options
```

---

## Service Registration Pattern

All services follow a conditional registration pattern — if the required Azure connection string or URI is configured, the real implementation is registered; otherwise, a mock is used. This enables local development without Azure infrastructure.

```csharp
if (string.IsNullOrWhiteSpace(baseUri))
    services.AddScoped<IConcertSearchService, MockConcertSearchService>();
else
    services.AddHttpClient<IConcertSearchService, RelecloudApiConcertSearchService>(...)
        .AddPolicyHandler(GetRetryPolicy())
        .AddPolicyHandler(GetCircuitBreakerPolicy());
```

### Naming Conventions

| Type | Convention | Example |
|------|-----------|---------|
| Interface | `I{Domain}Service` or `I{Domain}Repository` | `IConcertContextService`, `IConcertRepository` |
| HTTP implementation (frontend) | `RelecloudApi{Name}Service` | `RelecloudApiConcertService` |
| Azure implementation (API) | `Azure{Name}Service` | `AzureSearchConcertSearchService` |
| SQL implementation (API) | `SqlDatabase{Name}Service` | `SqlDatabaseConcertRepository` |
| Mock | `Mock{Name}Service` | `MockConcertSearchService` |

---

## Frontend Services (Relecloud.Web.CallCenter)

Registered in `Startup.ConfigureServices()`. Each pairs with a mock for local development.

| Interface | Real Implementation | Mock | Purpose |
|-----------|-------------------|------|---------|
| `IConcertContextService` | `RelecloudApiConcertService` | `MockConcertContextService` | Concert CRUD, user management, ticket queries |
| `IConcertSearchService` | `RelecloudApiConcertSearchService` | `MockConcertSearchService` | Full-text search with facets |
| `ITicketPurchaseService` | `RelecloudApiTicketPurchaseService` | `MockTicketPurchaseService` | Ticket checkout flow |
| `ITicketImageService` | `RelecloudApiTicketImageService` | `MockTicketImageService` | Download ticket PNG images |
| Distributed Cache | Azure Redis (`StackExchangeRedis`) | In-memory | Session + concert cache |

All HTTP implementations attach Polly retry + circuit breaker policies.

---

## API Services (Relecloud.Web.CallCenter.Api)

Registered in `Startup.ConfigureServices()`:

| Interface | Implementations | Condition |
|-----------|----------------|-----------|
| `IConcertRepository` | `SqlDatabaseConcertRepository` / `MockConcertRepository` | SQL connection string present |
| `IConcertSearchService` | `AzureSearchConcertSearchService` / `SqlDatabaseConcertSearchService` / `MockConcertSearchService` | Azure Search URI or SQL available |
| `ITicketManagementService` | `TicketManagementService` / `MockTicketManagementService` | SQL connection string present |
| `ITicketRenderingService` | `TicketRenderingService` / `MockTicketRenderingService` | SQL connection string present |
| `IPaymentGatewayService` | `MockPaymentGatewayService` | Always mock (placeholder for real payment processor) |
| `ITicketImageService` | `TicketImageService` (singleton) | Always registered, uses Azure Blob Storage |
| Distributed Cache | Azure Redis / In-memory | Redis connection string present |

### Application Initialization

`ApplicationInitializer` runs at startup:
1. Calls `IConcertRepository.Initialize()`
2. Creates database schema via `EnsureCreated()`
3. Seeds 1000 concerts with random data if database is empty
4. Enables SQL Server change tracking for Azure Search indexing

---

## Controllers & Endpoints

### Frontend Controllers (MVC)

#### `HomeController`
| Route | Method | Auth | Purpose |
|-------|--------|------|---------|
| `/` | GET | — | Homepage |
| `/Home/Error` | GET | — | Error page |

#### `ConcertController`
| Route | Method | Auth | Purpose |
|-------|--------|------|---------|
| `/Concert` | GET | — | List upcoming concerts |
| `/Concert/Details/{id}` | GET | — | Concert details |
| `/Concert/Search` | GET | — | Search with facets |
| `/Concert/Create` | GET/POST | Admin | Create concert |
| `/Concert/Edit/{id}` | GET/POST | Admin | Edit concert |
| `/Concert/Delete/{id}` | GET/POST | Admin | Delete concert |

#### `CartController`
| Route | Method | Auth | Purpose |
|-------|--------|------|---------|
| `/Cart` | GET | — | View cart |
| `/Cart/Add/{concertId}` | GET/POST | — | Add to cart |
| `/Cart/Remove/{concertId}` | POST | — | Remove from cart |
| `/Cart/Checkout` | GET/POST | Required | Checkout and pay |

Cart is stored in distributed session as `Dictionary<int, int>` (concertId → quantity).

#### `TicketController`
| Route | Method | Auth | Purpose |
|-------|--------|------|---------|
| `/Ticket` | GET | Required | List user's tickets (paginated, 5/page) |

#### `ImageController`
| Route | Method | Auth | Purpose |
|-------|--------|------|---------|
| `/webapi/Image/{imageName}` | GET | Required | Download ticket image (binary stream) |

### API Controllers (REST)

#### `ConcertController` — `/api/Concert`
| Route | Method | Auth | Purpose |
|-------|--------|------|---------|
| `/api/Concert/{id}` | GET | — | Get concert by ID |
| `/api/Concert` | POST | Admin | Create concert (returns 201) |
| `/api/Concert` | PUT | Admin | Update concert (returns 202) |
| `/api/Concert/{id}` | DELETE | Admin | Delete concert |
| `/api/Concert/GetUpcomingConcerts/{count}` | GET | — | Upcoming concerts |
| `/api/Concert/GetConcertsByIds?listOfIds=...` | GET | — | Batch get by IDs |

Validations: cannot make a concert visible without tickets; cannot delete visible or sold concerts.

#### `TicketController` — `/api/Ticket`
| Route | Method | Auth | Purpose |
|-------|--------|------|---------|
| `/api/Ticket/{id}` | GET | Required | Get ticket details |
| `/api/Ticket/ForUser/{userId}` | GET | Required | Paginated user tickets |
| `/api/Ticket/Purchase` | POST | Required | Purchase tickets |

Purchase flow: validate → create/update user → pre-auth payment → create customer → reserve tickets → capture payment → return 202.

#### `SearchController` — `/api/Search`
| Route | Method | Purpose |
|-------|--------|---------|
| `/api/Search/Concerts` | POST | Full-text search with facets (body: `SearchRequest`) |
| `/api/Search/SuggestConcerts?query=...` | GET | Autocomplete suggestions |

#### `UserController` — `/api/User`
| Route | Method | Purpose |
|-------|--------|---------|
| `/api/User/{id}` | GET | Get user by ID |
| `/api/User` | PATCH | Create or update user |

#### `ImageController` — `/api/Image`
| Route | Method | Auth | Purpose |
|-------|--------|------|---------|
| `/api/Image/{imageName}` | GET | Required | Retrieve ticket image from Blob Storage |

---

## Domain Models

All entities live in `Relecloud.Web.Models/ConcertContext/`.

### Core Entities

#### `Concert`
| Property | Type | Notes |
|----------|------|-------|
| `Id` | int | PK |
| `IsVisible` | bool | Controls public visibility |
| `Artist`, `Genre`, `Location`, `Title`, `Description` | string | Concert metadata |
| `Price` | double | Ticket price |
| `StartTime` | DateTimeOffset | Event date/time |
| `CreatedOn`, `CreatedBy`, `UpdatedOn`, `UpdatedBy` | — | Audit fields |
| `NumberOfTicketsForSale` | int? | Computed, not persisted (EF `Ignore`) |

#### `Ticket`
| Property | Type | Notes |
|----------|------|-------|
| `Id` | int | PK |
| `ImageName` | string | Blob Storage filename (`ticket-{id}.png`) |
| `ConcertId` → `Concert` | FK | Associated concert |
| `UserId` → `User` | FK | Azure AD ObjectId |
| `CustomerId` → `Customer` | FK | Payment customer |
| `TicketNumber` | string | Seat/ticket identifier |

#### `Customer`
| Property | Type | Notes |
|----------|------|-------|
| `Id` | int | PK |
| `Name` | string (75) | — |
| `Email` | string (75) | Unique index |
| `Phone` | string (16) | — |

#### `User`
| Property | Type | Notes |
|----------|------|-------|
| `Id` | string | Azure AD ObjectId (PK) |
| `DisplayName` | string | — |

#### `TicketNumber`
| Property | Type | Notes |
|----------|------|-------|
| `Id` | int | PK |
| `Number` | string | Unique per concert (composite index) |
| `ConcertId` | int | FK |
| `TicketId` | int? | FK (nullable — assigned when reserved) |

### Result Types

All write operations return typed result wrappers (not raw entities):

| Type | Extends | Key Properties |
|------|---------|---------------|
| `UpdateResult` | — | `Success`, `ErrorMessages` |
| `CreateResult` | `UpdateResult` | `NewId` |
| `DeleteResult` | `UpdateResult` | — |
| `PagedResult<T>` | — | `TotalCount`, `PageOfData` |

### Search Models (`Relecloud.Web.Models/Search/`)

- **`SearchRequest`**: query, sort, pagination (5/page), facet filters (PriceRange, Genre, Location)
- **`SearchResponse<T>`**: TotalCount, Results, Facets
- **`ConcertSearchResult`**: Concert fields + `Score`, `HitHighlights`
- **`SearchFacet`** / **`SearchFacetValue`**: Faceted navigation data

### Ticket Management Models (`Relecloud.Web.Models/TicketManagement/`)

- **`PurchaseTicketsRequest`**: UserId, PaymentDetails, ConcertIdsAndTicketCounts (`Dictionary<int, int>`)
- **`PurchaseTicketsResult`**: Status (Success/UnableToProcess), ErrorMessages
- **`PaymentDetails`**: Card info with validation (Visa only, MMYY expiration, `IValidatableObject`)

---

## Database (EF Core + SQL Server)

### DbContext: `ConcertDataContext`

| DbSet | Entity | Notes |
|-------|--------|-------|
| `Concerts` | `Concert` | `NumberOfTicketsForSale` ignored in model |
| `Customers` | `Customer` | Unique index on `Email` |
| `Users` | `User` | String PK (Azure AD ObjectId) |
| `Tickets` | `Ticket` | — |
| `TicketNumbers` | `TicketNumber` | Composite unique index on (`Number`, `ConcertId`) |

### Connection

```
SqlServer with EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: 3s)
```

### Migrations

Located in `Relecloud.Web.CallCenter.Api/Migrations/`. Initial schema created via `Database.EnsureCreated()` + seeded with 1000 concerts.

---

## Caching Strategy

### Distributed Cache (Redis or In-Memory)

| Cache Key | Scope | TTL | Invalidation |
|-----------|-------|-----|-------------|
| `UpcomingConcerts` | API + Frontend | 1 hour | Concert create/update/delete |
| `ConcertIdServiceMap` | API | — | — |
| Session data (cart) | Frontend | Session lifetime | User action |
| Token cache | Frontend | Token lifetime | Token expiration |

---

## Middleware Pipeline

### Frontend

```
ForwardedHeaders → HTTPS Redirect → Static Files → Routing
→ Authentication → Authorization → Session → HealthCheck(/healthz)
→ MVC Routes → Razor Pages
```

### API

```
AzureAppConfiguration (dynamic refresh) → Swagger (dev only)
→ IntermittentErrorMiddleware (demo) → HTTPS Redirect
→ Authentication → Authorization → HealthCheck(/healthz)
→ API Controllers
```

The `IntermittentErrorRequestMiddleware` is a demo feature controlled by `Api:App:RetryDemo` — it simulates transient 503 errors to demonstrate Polly resilience patterns.

---

## Configuration Hierarchy

| Key Pattern | Example | Scope |
|-------------|---------|-------|
| `App:*` | `App:RelecloudApi:BaseUri` | Frontend |
| `Api:*` | `Api:MicrosoftEntraId:ClientId` | API |
| `MicrosoftEntraId:*` | `MicrosoftEntraId:TenantId` | Frontend auth |
| `GraphBeta:*` | `GraphBeta:BaseUrl` | MS Graph integration |

Configuration sources (in priority order):
1. Azure App Configuration (`App:AppConfig:Uri`)
2. Azure Key Vault (referenced secrets)
3. `appsettings.json` / `appsettings.{Environment}.json`
4. User Secrets (development)
5. Environment variables

---

## Infrastructure as Code

Bicep templates in `infra/`. See [Deployment Topology](#deployment-topology-azure) for how these modules map to the multi-region hub-and-spoke architecture.

| Module | Purpose |
|--------|---------|
| `main.bicep` | Orchestrator — parameterized for single or multi-region |
| `modules/application-appservice.bicep` | App Service plans, frontend + backend web apps per region |
| `modules/application-resources.bicep` | SQL Database, Redis, Cognitive Search, Storage per region |
| `modules/shared-frontdoor.bicep` | Azure Front Door + WAF (global) |
| `modules/hub-network.bicep` | Hub VNet with Azure Firewall, Bastion, Key Vault private endpoint |
| `modules/spoke-network.bicep` | Spoke VNet per region with 6 subnets |
| `modules/peer-networks.bicep` | Hub ↔ Spoke VNet peering |
| `modules/private-dns-zones.bicep` | Private DNS Zones for all PaaS private endpoints |
| `modules/azure-monitor.bicep` | Log Analytics workspace, Application Insights |
| `modules/grant-secret-user.bicep` | Key Vault access for managed identities |
| `modules/application-post-config.bicep` | Post-deployment app settings and slot configuration |
| `core/` | Individual resource definitions (compute, database, identity, network, security, storage) |

Deployment via Azure Developer CLI (`azd provision` / `azd deploy`).

---

## Folder Structure

```
src/
├── Relecloud.Web.CallCenter/          # MVC Frontend
│   ├── Controllers/                   # MVC controllers (Home, Concert, Cart, Ticket, Image)
│   ├── Services/                      # HTTP client implementations (RelecloudApi*Service)
│   │   └── MockServices/             # Mock implementations for local dev
│   ├── Infrastructure/                # Roles, CacheKeys, ExtensionMethods, ApiConfiguration
│   ├── ViewModels/                    # View-specific DTOs
│   ├── Views/                         # Razor views
│   └── wwwroot/                       # Static assets
│
├── Relecloud.Web.CallCenter.Api/      # REST API Backend
│   ├── Controllers/                   # API controllers (Concert, Ticket, Search, User, Image)
│   ├── Services/                      # Business logic implementations
│   │   ├── SqlDatabaseConcertRepository/  # EF Core repository + DbContext
│   │   ├── TicketManagementService/       # Ticket reservation logic
│   │   ├── MockServices/                  # Mock implementations
│   │   └── ...                            # Search, rendering, payment services
│   ├── Infrastructure/                # Middleware, Roles, CacheKeys, ApplicationInitializer
│   └── Migrations/                    # EF Core migrations
│
├── Relecloud.Web.Models/             # Shared Library (no dependencies)
│   ├── ConcertContext/               # Entities: Concert, Ticket, Customer, User, TicketNumber
│   │   └── Result types: CreateResult, UpdateResult, DeleteResult, PagedResult<T>
│   ├── Search/                       # SearchRequest, SearchResponse, ConcertSearchResult, SearchFacet
│   ├── TicketManagement/             # PurchaseTicketsRequest/Result, PaymentDetails
│   └── Services/                     # Shared interfaces: IConcertContextService, IConcertSearchService, IPaymentGatewayService
│
└── Relecloud.Tests/                  # XUnit tests
```
