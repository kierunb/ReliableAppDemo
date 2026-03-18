---
description: "Generate or update the docs/Architecture.md file with a detailed architecture overview of the Relecloud application to guide the model for better results."
agent: "agent"
---

# Generate Architecture Documentation

You are tasked with creating or updating the [Architecture.md](../../docs/Architecture.md) file in the `docs/` folder. This document serves as a comprehensive architectural reference that guides the model when working with the Relecloud codebase.

## Context

Review these key files to understand the current architecture:

- [Frontend Startup (DI)](../../src/Relecloud.Web.CallCenter/Startup.cs)
- [API Startup (DI)](../../src/Relecloud.Web.CallCenter.Api/Startup.cs)
- [Frontend Program.cs](../../src/Relecloud.Web.CallCenter/Program.cs)
- [API Program.cs](../../src/Relecloud.Web.CallCenter.Api/Program.cs)
- [AzureExtensions.cs](../../src/Relecloud.Web.CallCenter.Api/AzureExtensions.cs)
- [Shared Models](../../src/Relecloud.Web.Models/ConcertContext/)
- [Copilot Instructions](../../.github/copilot-instructions.md)

Also scan all controllers, service interfaces, entity models, infrastructure helpers, and appsettings.json files in both projects.

## Required Sections

The Architecture.md MUST include these sections:

1. **System Overview** — ASCII diagram showing Frontend, API, data stores, Azure Front Door; project table with frameworks and roles
2. **Authentication & Authorization** — Entra ID setup for both projects, credential strategy from AzureExtensions, authorization policies
3. **Resilience Patterns** — Polly retry (jitter, count, delay), circuit breaker (threshold, duration), EF Core SQL retry
4. **Service Registration Pattern** — Conditional mock/real registration, naming conventions table
5. **Frontend Services** — Table of all interfaces, real/mock implementations, purpose
6. **API Services** — Table of all interfaces, implementations, conditions for registration
7. **Controllers & Endpoints** — Full route tables for all frontend MVC and API REST controllers with methods, auth, and purpose
8. **Domain Models** — All entities with property tables, result types, search models, ticket management models
9. **Database** — DbContext, DbSets, indexes, connection retry config, migrations location
10. **Caching Strategy** — Cache keys, TTL, invalidation triggers
11. **Middleware Pipeline** — Ordered pipeline for both frontend and API
12. **Configuration Hierarchy** — Key patterns, configuration sources in priority order
13. **Infrastructure as Code** — Bicep module overview
14. **Folder Structure** — Tree view of all projects with descriptions

## Guidelines

- Keep descriptions factual and concise — this is a reference document, not a tutorial
- Use tables for structured data (endpoints, services, models)
- Use ASCII diagrams for system topology
- Include code snippets only for patterns (e.g., conditional registration, resilience policies)
- Keep the document up-to-date with the actual code — verify every interface, controller, and model still exists
- Follow the conventions from [copilot-instructions.md](../../.github/copilot-instructions.md)
