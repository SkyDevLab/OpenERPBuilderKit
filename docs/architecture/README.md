# OpenERPBuilderKit Architecture

> **Status:** Milestone 2.1 — Backend foundation implemented (host, module kernel, module-owned persistence, health checks, tests). Authentication and business modules are not implemented yet.

This document describes the planned architecture for **OpenERPBuilderKit**. It serves as the blueprint for Milestone 2 (Core Application Infrastructure) and subsequent module development.

---

## 1. Modular Monolith

OpenERPBuilderKit is structured as a **Modular Monolith** running on ASP.NET Core 10:

- **Single Host Process**: All business modules are compiled into and hosted by a single ASP.NET Core web application.
- **Logical Isolation**: Each business capability (e.g., Identity, Inventory, Purchasing, Sales/CRM) is organized as an independent module with its own domain models, persistence configuration, and HTTP endpoints.
- **Operational Simplicity**: Local development, debugging, ACID transactions, and self-hosted Docker deployments require only one backend service and one database instance—avoiding premature distributed-systems complexity.

```mermaid
flowchart TD
    UI["React + TypeScript Dashboard"] -->|REST + OpenAPI| Host["ASP.NET Core 10 Host"]
    Host --> Identity["Identity & Permissions Module"]
    Host --> Inventory["Inventory Module"]
    Host --> Purchasing["Purchasing Module"]
    Host --> CRM["Sales & CRM Module"]
    Inventory -.->|Integration Events / Contracts| Purchasing
    CRM -.->|Integration Events / Contracts| Inventory
```

---

## 2. Domain-Driven Design (Where Appropriate)

OpenERPBuilderKit applies **pragmatic Domain-Driven Design (DDD)** without ceremony for simple CRUD:

- **Bounded Contexts**: Each module maps to a bounded context with its own ubiquitous language (e.g., a "Product" in Inventory focuses on SKU and stock levels, while a "Quote Line" in Sales focuses on pricing and customer terms).
- **Rich Domain Models for Complex Invariants**: Entities and aggregates with non-trivial business rules (such as stock reservations, purchase order state transitions, or quote-to-order conversion) encapsulate state changes behind domain methods rather than anemic setters.
- **Pragmatic Queries**: Read-heavy endpoints (lists, dashboards, reports) may project directly via Entity Framework Core without unnecessary repository or abstraction layers.

---

## 3. Module Boundaries

Each module is expected to follow a clear internal structure:

- **Public Contracts (`*.Contracts`)**: DTOs, integration events, and public service interfaces exposed to other modules.
- **Internal Implementation**: Domain entities, EF Core `DbContext` (or module schema configuration), application handlers/services, and REST API endpoints.
- **Data Ownership**: Modules own their tables/schemas. One module must **never** query or mutate another module's database tables directly; cross-module reads or writes go through public contracts or domain/integration events.

---

## 4. Dependency Direction

Dependencies flow strictly inward and downward:

```text
Host (Composition Root)
  ├── Module A (Implementation) ──> Module A.Contracts
  ├── Module B (Implementation) ──> Module B.Contracts
  │                                  ▲
  └── Module A (Implementation) ─────┘ (only via Contracts, never Implementation)
```

- **Host -> Modules**: The ASP.NET Core host references modules to register their DI services, DbContexts, and endpoints.
- **Module -> Shared Kernel**: Modules may depend on a minimal shared kernel for cross-cutting primitives (e.g., `IModule`, base entity/audit interfaces, result/error types, permission definitions).
- **Module -> Other Module**: Allowed **only** through the target module's public `Contracts` assembly/namespace or an in-process event bus. Direct references between module internals are prohibited and will be enforced via architecture tests.

---

## 5. API and Frontend Separation

- **Backend**: Exposes versioned RESTful JSON endpoints documented via **OpenAPI** (`Microsoft.AspNetCore.OpenApi` / Swagger UI in development).
- **Frontend**: A standalone **React + TypeScript** single-page application (SPA) located in its own workspace/folder.
- **Contract-Driven Integration**: The frontend communicates exclusively over HTTP/REST and is decoupled from backend internals. OpenAPI specifications will be used to generate or validate TypeScript API types.
- **Deployment**: In production/Docker, the built React static assets can either be served by the ASP.NET Core host or behind a reverse proxy (e.g., Nginx/Caddy).

---

## 6. Database Strategy

- **ORM**: Entity Framework Core.
- **Supported Providers**:
  - **SQLite**: Zero-configuration default for local development, evaluation, and lightweight single-node deployments.
  - **PostgreSQL**: Recommended production database for concurrency, indexing, and multi-user workloads.
- **Schema Isolation**: Each module uses a dedicated database schema (e.g., `identity`, `inventory`, `purchasing`, `crm`) in PostgreSQL, or prefixed table naming conventions in SQLite where schemas are not supported.
- **Migrations**: Each module manages its own EF Core migrations independently to preserve module autonomy.

### Implementation (Milestone 2.1, see [ADR-0006](../decisions/0006-module-owned-persistence.md) and [ADR-0007](../decisions/0007-production-configuration-and-migrations.md))

```text
Infrastructure.Persistence                Modules.Identity.Persistence (internal)
  ModuleDbContext (abstract, thin)  <──── IdentityDbContext (abstract, Schema = "identity")
    - schema / table-prefix convention       ├── SqliteIdentityDbContext   -> Migrations/Sqlite
    - module-ownership guard                 └── PostgresIdentityDbContext -> Migrations/Postgres
    - SQLite DateTimeOffset -> UTC ticks
  AuditTimestampsInterceptor (sync + async SaveChanges)
  AddModuleDbContext<TContext, TSqlite, TPostgres>(configuration, schema)
  ModuleDatabaseMigrator, DatabaseHealthCheck (readiness)
```

| Concern | PostgreSQL | SQLite |
| --- | --- | --- |
| Table location | schema per module (`identity.users`) | prefix per module (`identity_users`) |
| Migration history | `identity.__EFMigrationsHistory` | `__EFMigrationsHistory_identity` |
| `DateTimeOffset` | `timestamptz` (UTC) | `INTEGER` UTC ticks (translatable comparisons/ordering) |
| Production migrations | idempotent script or migration bundle | migration bundle |

- `CreatedAtUtc` and `UpdatedAtUtc` on `EntityBase` are maintained only by `AuditTimestampsInterceptor`. `CreatedAtUtc` cannot be overwritten on update, and values are normalised to UTC.
- A module context rejects entity types from other module assemblies. Other modules must use the module's `*.Contracts` assembly, never its tables.
- `/health/ready` is unhealthy when the database is unreachable or any module has pending migrations. `/health/live` never touches the database.

---

## 7. Authentication and Authorization

- **Authentication**: ASP.NET Core Identity (or equivalent token/cookie-based authentication) supporting local user accounts, with clean extension points for external OIDC/OAuth2 providers later.
- **Authorization**: Policy-based and permission-based RBAC.
  - Modules declare their own granular permission constants (e.g., `inventory.items.read`, `inventory.items.write`).
  - Roles aggregate permissions and are assigned to users.
  - Endpoints enforce permissions declaratively via ASP.NET Core authorization policies.

---

## 8. Module Extensibility

OpenERPBuilderKit is designed to be extended by downstream adopters:

- **IModule Convention**: Each module implements a lightweight registration contract (service registration + endpoint mapping) discovered or wired in the Host composition root.
  - `IModule` in `OpenERPBuilderKit.Core` has no web dependency. It provides a validated `ModuleDescriptor` (name, version, route prefix), `RegisterServices` and `InitializeAsync`.
  - `IWebModule` in `OpenERPBuilderKit.Infrastructure.Modules` adds the ASP.NET Core concerns: `ConfigureMiddleware(IApplicationBuilder)` and `MapEndpoints(IEndpointRouteBuilder)`.
  - The host calls `AddModules(...)`, which rejects duplicate module types, duplicate names and invalid descriptors. It then calls `UseModuleMiddleware()`, `MapModuleEndpoints()` and `InitializeModulesAsync()`.
- **Adding Custom Modules**: Adopters can add new modules (e.g., Manufacturing, HR, Accounting) following the same boundary rules without modifying core modules.
- **Customizing Core Modules**: Because OpenERPBuilderKit is distributed as a starter kit template, adopters own the generated codebase and can customize entities, workflows, and UI views directly.

---

## 9. Testing Strategy

All automated tests use **xUnit** on the backend:

- **Unit Tests**: Fast, isolated tests for domain invariants, state transitions, and business logic with no database or HTTP dependencies.
- **Integration Tests**: End-to-end API tests use `WebApplicationFactory` against real SQLite temp files to verify EF Core mappings, migrations and readiness behaviour. Authorization policies will be added with authentication. PostgreSQL tests run against a real server given by `OPENERP_TEST_POSTGRES_CONNECTION`; CI provides a PostgreSQL 17 service container. With `OPENERP_REQUIRE_POSTGRES_TESTS=true`, CI fails instead of skipping when the server is missing, and it also fails if any test was skipped.
- **Architecture Tests**: `OpenERPBuilderKit.Tests.Architecture` contains reflection-based tests that check assembly references and types. They verify that:
  - Core does not reference Infrastructure, EF Core or ASP.NET Core;
  - Infrastructure does not reference modules;
  - modules reference other modules only through `.Contracts` assemblies;
  - module persistence types are internal and mapped only to the module's own schema or prefix.

  `ModuleCoverageTests` proves the rules run over exactly the modules the API composes. It compares the scanned module assemblies against the API's transitive `ProjectReference` graph, its compiled references and the `IModule` types its host registers. It fails on any module that is missing or unexpected.
- **Frontend Tests**: Component and integration tests for critical React + TypeScript workflows (to be established in Milestone 4).
