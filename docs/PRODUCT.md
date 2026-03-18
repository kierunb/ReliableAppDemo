# Relecloud — Product Overview

Relecloud is a **concert ticketing application** built for call center agents. Agents use the web interface to search for concerts, build a cart on behalf of customers, process ticket purchases, and manage issued tickets — all backed by the [Azure Reliable Web App pattern](https://learn.microsoft.com/azure/architecture/web-apps/guides/reliable-web-app/dotnet/plan-implementation) for production-grade resilience and security.

---

## User Roles

| Role | Capabilities |
|------|-------------|
| **Call Center Agent** (authenticated) | Search concerts, add to cart, checkout on behalf of customers, view purchased tickets and ticket images |
| **Administrator** | All agent capabilities + create, edit, and delete concerts |
| **Anonymous** | Browse upcoming concerts, search, view concert details |

Authentication is handled via **Microsoft Entra ID** (OpenID Connect). Role assignment (`Administrator`) controls access to concert management features.

---

## Features

### Concert Browse & Search

- **Upcoming concerts** displayed on the homepage with artist, date, location, and price
- **Full-text search** with autocomplete suggestions
- **Faceted filtering** by price range, genre, and location
- **Sorting** by price or event date (ascending/descending)
- **Pagination** — 5 results per page

### Concert Management (Admin)

- **Create** new concerts with artist, title, description, genre, location, price, date, and visibility toggle
- **Edit** existing concert details
- **Delete** concerts (blocked if the concert is publicly visible or has sold tickets)
- **Visibility control** — concerts must have tickets available before being made visible

### Shopping Cart

- **Add** tickets for one or more concerts with quantity selection
- **Remove** individual items from the cart
- **Cart summary** showing line items, quantities, and total price
- Cart state stored in the server-side session (Redis in production, in-memory locally)

### Checkout & Payment

- **Customer details** form: name, email, phone
- **Payment form**: cardholder name, card number (Visa), expiration (MM/YY), security code
- **Test card selector** — pre-filled demo cards for success and failure scenarios
- Payment processing uses a **mock gateway** (no real charges); ready for integration with a real payment processor
- Purchase flow: validate → pre-authorize payment → create customer record → reserve tickets → capture payment

### Ticket Management

- **My Tickets** view — paginated list of all tickets purchased by the authenticated user (5 per page)
- Each ticket shows artist, concert date, and ticket number
- **Ticket images** — PNG images generated server-side on purchase, stored in Azure Blob Storage, downloadable via the UI

---

## Reliability & Operational Features

These capabilities are transparent to end users but critical for production operations:

| Pattern | Behavior |
|---------|----------|
| **Retry with jitter** | Frontend automatically retries failed API calls (3 retries, decorrelated jitter backoff from 500 ms) |
| **Circuit breaker** | After 5 consecutive API failures, the circuit opens for 30 seconds — requests fail fast without hitting the API |
| **Cache-aside** | Upcoming concerts cached in Redis for 1 hour; cache invalidated on create/update/delete |
| **Database retry** | EF Core retries SQL Server transient errors (5 retries, 3-second delay) |
| **Multi-region failover** | Azure Front Door routes traffic to the primary region; automatic failover to the secondary region on health probe failure |
| **Transient error simulation** | Demo middleware (`RetryDemo` setting) injects 503 errors at configurable intervals to demonstrate resilience patterns live |

---

## Monitoring & Observability

- **Application Insights** — request/response telemetry, dependency tracking, custom events (`AddToCart`, `RemoveFromCart`, `CheckoutCart`)
- **Log Analytics** — centralized log aggregation across both frontend and API
- **Health checks** — `/healthz` endpoint on both services for load balancer probes

---

## Technology Stack

| Layer | Technology |
|-------|-----------|
| Frontend | ASP.NET Core 8.0 MVC, Razor Views, Bootstrap |
| Backend API | ASP.NET Core 8.0 REST API, Swagger/OpenAPI (dev) |
| Database | SQL Server via EF Core |
| Search | Azure Cognitive Search (with SQL fallback) |
| Cache | Azure Cache for Redis (with in-memory fallback) |
| Storage | Azure Blob Storage (ticket images) |
| Auth | Microsoft Entra ID + Microsoft.Identity.Web |
| Infrastructure | Azure App Service, Front Door + WAF, VNet with private endpoints |
| IaC | Bicep + Azure Developer CLI (`azd`) |
