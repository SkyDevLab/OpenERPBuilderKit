# OpenERPBuilderKit Roadmap

This roadmap outlines the planned development phases for **OpenERPBuilderKit**. Milestones are sequential in priority, though later documentation and design work may overlap.

> **Current Status:** Milestone 2.1 — Architecture corrections (module-owned persistence, PostgreSQL CI, production configuration hardening). Milestone 3 (Authentication and Permissions) is next.

---

## Milestone 1: Repository Foundation *(Done)*
- Establish GitHub repository structure, governance files, and licensing.
- Define initial architecture documentation and Architecture Decision Records (ADRs).
- Configure `.editorconfig`, `.gitignore`, issue templates, and CI workflow skeletons.
- Establish `templates/`, `samples/`, and `tests/` scaffolding.

## Milestone 2: Core Application Infrastructure *(Done)*
- Create the .NET solution structure (`src/`, `tests/`).
- Implement the ASP.NET Core 10 host application, configuration, and OpenAPI setup.
- Establish shared kernel / module abstraction primitives (module registration, endpoints, EF Core DbContext conventions).
- Configure PostgreSQL and SQLite provider support and migration strategy.
- Set up xUnit integration and unit test infrastructure.

### Milestone 2.1: Architecture Corrections *(Current)*
- Module-owned DbContexts, configurations and per-provider migrations with isolated migration history ([ADR-0006](docs/decisions/0006-module-owned-persistence.md)).
- PostgreSQL service container in CI with mandatory integration tests; validated migration bundles and idempotent scripts.
- No credentials in configuration files; fail-fast configuration validation; readiness reports pending migrations ([ADR-0007](docs/decisions/0007-production-configuration-and-migrations.md)).
- Audit timestamp interceptor, SQLite `DateTimeOffset` handling, module registration validation, central package management, architecture tests.

## Milestone 3: Authentication and Permissions
- Implement user authentication (local accounts, JWT/cookie session strategy).
- Implement role-based access control (RBAC) and granular module permissions.
- Add audit logging hooks and seed/bootstrap admin setup for local development.

## Milestone 4: Dashboard
- Scaffold the React + TypeScript administration dashboard.
- Set up API client generation/integration against the backend OpenAPI spec.
- Implement authentication flows, navigation shell, role-aware UI, and core settings views.

## Milestone 5: ERP Modules
- **Inventory Management**: Products/SKUs, warehouses, stock levels, stock movements.
- **Purchasing & Supplier Management**: Suppliers, purchase orders, goods receipt.
- **Order & Billing Foundations**: Core order lifecycle and cross-module integration events.

## Milestone 6: CRM Modules
- **Customer & Contact Management**: Accounts, contacts, interaction logs.
- **Sales Pipeline**: Leads, opportunities, quotes, and conversion to sales orders.

## Milestone 7: Docker and Local Deployment
- Provide production-ready `Dockerfile` definitions for backend and frontend.
- Provide `docker-compose.yml` profiles for local SQLite and PostgreSQL self-hosted deployments.
- Document backup, environment variables, reverse proxy, and upgrade procedures.

## Milestone 8: Template Packaging
- Package the starter kit as `dotnet new` templates (`template.json` configurations).
- Support parameterization (e.g., project name, database provider choice, optional modules).
- Validate template instantiation in CI.

## Milestone 9: NuGet Publication
- Publish `OpenERPBuilderKit.Templates` (and any shared core packages if applicable) to NuGet.org.
- Automate release versioning, changelog generation, and package signing/verification.

## Milestone 10: Visual Studio Integration
- Provide Visual Studio project/solution template integration (`.vstemplate` / VSIX or template pack metadata).
- Document Visual Studio and Rider/VS Code developer workflows.
