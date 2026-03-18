<!--
  Sync Impact Report
  ==================
  Version change: N/A → 1.0.0 (initial adoption)
  Modified principles: N/A (first version)
  Added sections:
    - Core Principles (5): Code Quality, Testing Standards, UX Consistency,
      Security, Performance Requirements
    - Technology Constraints
    - Development Workflow & Quality Gates
    - Governance
  Removed sections: N/A
  Templates requiring updates:
    - .specify/templates/plan-template.md ✅ no update needed (dynamic gates)
    - .specify/templates/spec-template.md ✅ no update needed (flexible criteria)
    - .specify/templates/tasks-template.md ✅ no update needed (phases compatible)
  Follow-up TODOs: none
-->

# Relecloud Constitution

## Core Principles

### I. Code Quality

- Every service MUST follow the conditional registration pattern:
  define an interface, create both an Azure/HTTP and a mock
  implementation, and register conditionally in `Startup.ConfigureServices()`.
- Naming conventions are mandatory: `I{Domain}Service` for interfaces,
  `RelecloudApi{Name}Service` or `Azure{Name}Service` for real
  implementations, `Mock{Name}Service` for mocks.
- Write operations MUST return typed result wrappers (`CreateResult`,
  `UpdateResult`, `DeleteResult`). Raw entities or exceptions MUST NOT
  be used for expected operation outcomes.
- Audit fields (`CreatedOn`, `CreatedBy`, `UpdatedOn`, `UpdatedBy`)
  MUST be present on all persisted entities and tracked automatically
  by `ConcertDataContext`.
- Configuration keys MUST use hierarchical `:` separator format
  (e.g., `App:RelecloudApi:BaseUri`).
- Code MUST compile without warnings. Unused `using` directives,
  unreachable code, and suppressed warnings without justification are
  prohibited.

**Rationale**: Uniform patterns reduce onboarding friction, prevent
inconsistent error handling, and make the codebase navigable by
convention rather than documentation alone.

### II. Testing Standards

- Every new feature MUST include XUnit tests in `Relecloud.Tests`.
- Unit tests MUST cover all service-layer logic. Mock implementations
  MUST be used to isolate the system under test from external
  dependencies (database, HTTP, blob storage).
- Integration-level tests MUST be written for:
  - New API endpoint contracts (request/response shape and status codes).
  - Changes to service interfaces in `Relecloud.Web.Models`.
  - Frontend-to-API communication paths using `HttpClient` with Polly.
- All tests MUST pass (`dotnet test src/Relecloud.Tests/Relecloud.Tests.csproj`)
  before a feature is considered complete.
- Test names MUST follow the pattern
  `MethodName_StateUnderTest_ExpectedBehavior`.

**Rationale**: The two-tier architecture with shared models creates
contract surfaces that silently break without tests. Enforced testing
catches regressions at the boundary where frontend meets API.

### III. User Experience Consistency

- All user-facing views MUST use the existing Razor layout and
  Bootstrap theme. Custom CSS MUST NOT override the shared stylesheet
  without explicit justification.
- Paginated lists MUST default to 5 items per page, matching the
  established convention for concerts and tickets.
- Form validation MUST surface inline error messages next to the
  offending field; server-side validation errors MUST be mapped back
  to `ModelState` and displayed via the shared validation summary.
- User-visible text MUST be externalized in resource files or view
  constants — no magic strings embedded in controllers or services.
- Administrative actions (create, edit, delete concerts) MUST require
  the `Administrator` role; the UI MUST hide controls that the current
  user is not authorized to use.

**Rationale**: Call center agents rely on a predictable, consistent
interface during live customer interactions. Visual or behavioral
inconsistency causes confusion and slows ticket processing.

### IV. Security

- Authentication MUST use Microsoft Entra ID via
  `Microsoft.Identity.Web`. No custom authentication schemes are
  permitted.
- All API endpoints that modify data MUST require a valid bearer token
  with appropriate role claims.
- Anti-forgery tokens MUST be present on every form POST in the MVC
  frontend.
- User input MUST be validated at the controller boundary. Entity
  Framework parameterized queries MUST be used for all database access;
  raw SQL string concatenation is prohibited.
- Secrets (connection strings, client secrets, API keys) MUST NOT
  appear in source code or `appsettings.json`. Use Azure Key Vault
  references via App Configuration, or user secrets for local
  development.
- Dependencies MUST be kept up to date; known CVEs reported by
  `dotnet list package --vulnerable` MUST be resolved before merge.

**Rationale**: The application handles customer PII (name, email,
phone, payment details). A security breach would violate customer trust
and potentially regulatory requirements.

### V. Performance Requirements

- API responses for read operations (concert list, search, ticket list)
  MUST complete within 500 ms at the 95th percentile under normal load.
- The cache-aside pattern MUST be used for frequently read, infrequently
  written data. Cache TTL MUST be explicitly configured (current
  default: 1 hour for upcoming concerts).
- Polly resilience policies MUST be applied to every `HttpClient`
  registration that calls the backend API: retry with decorrelated
  jitter (3 retries from 500 ms) and circuit breaker (5 failures,
  30-second break).
- EF Core queries MUST NOT trigger N+1 patterns. Use `.Include()` or
  projection (`Select`) to load related data in a single round trip.
- Database connections MUST use the configured retry policy (5 retries,
  3-second delay) for transient fault tolerance.
- New endpoints MUST emit Application Insights telemetry (request
  duration, dependency calls) without requiring manual instrumentation
  beyond the existing middleware pipeline.

**Rationale**: The Reliable Web App pattern depends on measurable
resilience. Without explicit performance gates, degradation creeps in
undetected until it causes production outages.

## Technology Constraints

- **Runtime**: .NET 8.0 (SDK pinned via `src/global.json` with
  `rollForward: latestFeature`).
- **Frontend**: ASP.NET Core MVC with Razor Views and Bootstrap.
- **Backend**: ASP.NET Core REST API with Swagger/OpenAPI in
  development.
- **ORM**: Entity Framework Core with SQL Server provider.
- **Search**: Azure Cognitive Search (SQL fallback for local dev).
- **Cache**: Azure Cache for Redis (in-memory fallback for local dev).
- **Storage**: Azure Blob Storage for ticket images.
- **Auth**: Microsoft Entra ID + `Microsoft.Identity.Web`.
- **IaC**: Bicep + Azure Developer CLI (`azd`).
- **Resilience**: Polly (retry + circuit breaker on all HTTP clients).

New dependencies MUST be justified against existing stack capabilities.
Framework upgrades MUST be validated against all three projects and the
test suite before merge.

## Development Workflow & Quality Gates

1. **Branch**: Create a feature branch from `main`.
2. **Build**: `dotnet build` MUST succeed with zero warnings for both
   `Relecloud.Web.CallCenter` and `Relecloud.Web.CallCenter.Api`.
3. **Test**: `dotnet test src/Relecloud.Tests/Relecloud.Tests.csproj`
   MUST pass with all tests green.
4. **Review**: Every PR MUST be reviewed by at least one team member.
   The reviewer MUST verify compliance with all five core principles.
5. **Deploy**: Infrastructure changes MUST be validated with
   `azd provision --preview` before applying. Application changes
   deploy via `azd deploy`.

Merges to `main` with failing builds or tests are prohibited.

## Governance

- This constitution supersedes ad-hoc conventions. When a principle
  conflicts with existing code, the principle governs new work; existing
  violations MUST be tracked and remediated incrementally.
- Amendments require: (a) a written proposal describing the change and
  its rationale, (b) review and approval by the team, and (c) a
  version bump following semantic versioning (MAJOR for removals or
  redefinitions, MINOR for additions, PATCH for clarifications).
- Every PR review MUST include a constitution compliance check against
  the five core principles.
- Refer to [CONTRIBUTING.md](../../CONTRIBUTING.md) and
  [developer-experience.md](../../developer-experience.md) for runtime
  development guidance.

**Version**: 1.0.0 | **Ratified**: 2026-03-18 | **Last Amended**: 2026-03-18
