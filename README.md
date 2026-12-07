<p align="center">
  <img src="docs/assets/logo.png" alt="OpenERPBuilderKit Logo" width="260" />
</p>

# OpenERPBuilderKit

[![NuGet](https://img.shields.io/nuget/v/OpenERPBuilderKit.Templates.svg?color=0b66c3&label=NuGet%20Template)](https://www.nuget.org/packages/OpenERPBuilderKit.Templates)
[![CI](https://github.com/SkyDevLab/OpenERPBuilderKit/actions/workflows/ci.yml/badge.svg)](https://github.com/SkyDevLab/OpenERPBuilderKit/actions/workflows/ci.yml)
[![Website](https://img.shields.io/badge/Website-GitHub%20Pages-0d9468.svg)](https://skydevlab.github.io/OpenERPBuilderKit/)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

**OpenERPBuilderKit** is a production-oriented, open-source **.NET 10 Modular Monolith** ERP and CRM starter kit and `dotnet new` project template. It provides strict module boundaries, multi-provider EF Core 10 persistence (SQLite + PostgreSQL 17), Identity & RBAC, Inventory Management, a React + TypeScript frontend foundation, and automated architecture/integration test suites out of the box.

- **Website:** https://skydevlab.github.io/OpenERPBuilderKit/
- **NuGet Package:** [`OpenERPBuilderKit.Templates`](https://www.nuget.org/packages/OpenERPBuilderKit.Templates)
- **Repository:** https://github.com/SkyDevLab/OpenERPBuilderKit

---

## Table of Contents

- [Quick Start (`dotnet new openerp`)](#quick-start-dotnet-new-openerp)
- [Implemented Modules & Features](#implemented-modules--features)
- [Solution Architecture](#solution-architecture)
- [API & Permission Surface](#api--permission-surface)
- [Configuration & Database Providers](#configuration--database-providers)
- [Frontend Foundation (`frontend/`)](#frontend-foundation-frontend)
- [Testing & Quality Gates](#testing--quality-gates)
- [Documentation & ADRs](#documentation--adrs)
- [Roadmap](#roadmap)
- [Contributing & License](#contributing--license)

---

## Quick Start (`dotnet new openerp`)

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Node.js 20+](https://nodejs.org/) *(only required when running or building `frontend/`)*
- PostgreSQL 17 *(optional for local dev — SQLite is configured out of the box)*

### 1. Install the Template from NuGet.org

```bash
dotnet new install OpenERPBuilderKit.Templates
```

### 2. Scaffold Your ERP Solution

```bash
dotnet new openerp -n MyBusinessERP
cd MyBusinessERP
```

### 3. Restore, Build, and Run Tests

```bash
dotnet restore
dotnet build -c Release
dotnet test -c Release
```

### 4. Run the API Host

```bash
dotnet run --project src/MyBusinessERP.Api
```

### 5. Run the React + TypeScript Frontend

```bash
cd frontend
npm install
npm run dev
```

---

## Implemented Modules & Features

### 1. Modular Monolith Core & Persistence
- **Explicit Module Registration:** Modules implement `IModule` / `IWebModule` (`src/OpenERPBuilderKit.Core` and `src/OpenERPBuilderKit.Infrastructure`).
- **Module-Owned `ModuleDbContext`:** Each module owns its entities, EF Core configurations, schema isolation, and separate migration history table ([ADR-0006](docs/decisions/0006-module-owned-persistence.md)).
- **Dual Database Support:** First-class SQLite (local/dev) and PostgreSQL 17 (production) provider-specific migrations and validated idempotent SQL scripts ([ADR-0007](docs/decisions/0007-production-configuration-and-migrations.md)).
- **Observability & Health:** `/health`, `/health/live`, and `/health/ready` (reports pending EF Core migrations).

### 2. Identity, Authentication & RBAC (`OpenERPBuilderKit.Modules.Identity`)
- **JWT + Rotating Refresh Tokens:** Short-lived JWT Bearer access tokens paired with SHA-256-hashed opaque refresh tokens (`HttpOnly` cookie for browsers + opt-in `/auth/refresh/token` for non-browser clients) and token-replay detection ([ADR-0009](docs/decisions/0009-jwt-and-refresh-token-authentication.md)).
- **Module-Owned Permissions:** Modules declare permissions via `IPermissionProvider` without circular dependencies on Identity, synchronized into the database with obsolete-permission soft-marking ([ADR-0010](docs/decisions/0010-module-owned-permission-registration.md)).
- **Authorization & Security Hardening:** Declarative `.RequirePermission(...)` endpoint policies, `SecurityStamp` cache invalidation, account lockout, security audit logs, safe initial admin bootstrap, CORS allowlists, HTTPS/HSTS, and trusted `ForwardedHeaders`.

### 3. Inventory Management (`OpenERPBuilderKit.Modules.Inventory`)
- **Catalog & Warehousing:** Product categories, products, units of measure (with decimal precision enforcement), warehouses, and storage locations.
- **Stock Engine & Immutable Ledger:** Opening stock, receipts, issues, adjustments, atomic inter-location/inter-warehouse transfers, and compensating transfer reversals ([ADR-0008](docs/decisions/0008-inventory-stock-balance-and-concurrency.md)).
- **Concurrency & Idempotency:** Optimistic concurrency with conflict retry on concurrent first-time `StockBalance` creation, database-level non-negative constraints, `StockOperationIdempotency`, and balance reconciliation.

### 4. React + TypeScript Frontend (`frontend/`)
- **Clean Architecture:** Built with React, TypeScript, Vite, and React Router ([Frontend Architecture](docs/architecture/frontend.md)).
- **Auth & RBAC Integration:** Typed `httpClient` with automatic refresh-token retry, `AuthContext`, `ProtectedRoute`, and `PermissionGate` for permission-aware navigation and UI controls.

### 5. `.NET` Template Packaging (`OpenERPBuilderKit.Templates`)
- Distributed on NuGet.org (`dotnet new openerp`) with clean `sourceName` symbol replacement, `.editorconfig` compliance (`dotnet format --verify-no-changes`), and automated CI + NuGet Trusted Publishing (OIDC). See [Template & NuGet Guide](docs/templates/README.md).

---

## Solution Architecture

```text
OpenERPBuilderKit/
├── src/
│   ├── OpenERPBuilderKit.Core/               # Domain abstractions, IPermissionProvider, validation
│   ├── OpenERPBuilderKit.Infrastructure/     # ModuleDbContext, PermissionCatalog, migrator
│   ├── OpenERPBuilderKit.Modules.Identity/   # Auth, JWT/Refresh tokens, RBAC, audit logs
│   ├── OpenERPBuilderKit.Modules.Inventory/  # Catalog, warehouses, stock engine & ledger
│   └── OpenERPBuilderKit.Api/                # ASP.NET Core 10 host, OpenAPI, security hardening
├── frontend/                                 # React + TypeScript + Vite administration SPA
├── tests/
│   ├── OpenERPBuilderKit.Tests.Unit/         # Domain, permission & service unit tests
│   ├── OpenERPBuilderKit.Tests.Architecture/ # Module isolation & endpoint auth rules
│   └── OpenERPBuilderKit.Tests.Integration/  # SQLite & PostgreSQL 17 integration tests
├── templates/OpenERPBuilderKit.Templates/    # NuGet template package definition
├── website/                                  # Static documentation & landing site (GitHub Pages)
└── docs/                                     # Architecture docs, module specs, security & ADRs
```

---

## API & Permission Surface

### Identity Module (`/api/v1/identity`)
- **Authentication & Session:** `POST /auth/login`, `POST /auth/refresh`, `POST /auth/refresh/token`, `POST /auth/logout`, `POST /auth/forgot-password`, `POST /auth/reset-password`
- **Current User:** `GET /me`, `POST /me/change-password`, `GET /status`
- **Administration:** `/users` (`GET`, `POST`, `activate`, `deactivate`, `PUT /roles`), `/roles` (`GET`, `POST`, `PUT`, `PUT /permissions`), `GET /permissions`
- **Permissions (`IdentityPermissions`):** `identity.users.read`, `identity.users.manage`, `identity.roles.read`, `identity.roles.manage`, `identity.roles.assign`

### Inventory Module (`/api/inventory`)
- **Catalog:** `/categories`, `/units`, `/products` (`GET`, `POST`, `PUT`, `DELETE`)
- **Warehousing:** `/warehouses`, `/warehouses/{warehouseId}/locations`, `/locations/{id}`
- **Stock & Ledger:** `GET /stock`, `GET /stock/{productId}`, `GET /stock/reconciliation`, `GET /movements`, `POST /opening-stock`, `POST /receipts`, `POST /issues`, `POST /adjustments`, `POST /transfers`, `POST /transfers/{transferGroupId}/reverse`
- **Permissions (`InventoryPermissions`):** `inventory.products.{read,manage}`, `inventory.categories.{read,manage}`, `inventory.units.{read,manage}`, `inventory.warehouses.{read,manage}`, `inventory.stock.{read,open,receive,issue,adjust,transfer,reverse}`

---

## Configuration & Database Providers

| Setting | Local Development (`SQLite`) | Production (`PostgreSQL`) |
| --- | --- | --- |
| `Database:Provider` | `Sqlite` | `PostgreSQL` |
| `Database:ConnectionString` | `Data Source=openerp.dev.db` | `Host=...;Port=5432;Database=...;Username=...;Password=...` |
| `Identity:Jwt:SigningKey` | Ephemeral key in `Development` | Required ≥ 32 chars (fail-fast in Production) |

See [Security & Deployment Hardening](docs/security/README.md) for reverse-proxy, CORS, HTTPS/HSTS, and initial administrator bootstrap configuration.

---

## Frontend Foundation (`frontend/`)

```bash
cd frontend
npm ci
npm test
npm run build
```

Set `VITE_API_BASE_URL` (see `frontend/.env.example`) when pointing the Vite dev server or production build at a separate API origin.

---

## Testing & Quality Gates

The CI pipeline (`.github/workflows/ci.yml`) enforces:
- `dotnet format OpenERPBuilderKit.sln --verify-no-changes`
- `dotnet build OpenERPBuilderKit.sln -c Release` (0 warnings / 0 errors)
- `OpenERPBuilderKit.Tests.Unit` (domain & service logic)
- `OpenERPBuilderKit.Tests.Architecture` (module isolation & endpoint `.RequirePermission(...)` enforcement)
- `OpenERPBuilderKit.Tests.Integration` (SQLite + mandatory PostgreSQL 17 container tests with 0 skipped tests)
- Idempotent PostgreSQL migration script generation & double-apply validation
- Template pack, `dotnet new openerp` generation, and full test pass on the generated solution

---

## Documentation & ADRs

- [Architecture Decision Records (ADRs)](docs/decisions/README.md) (`0001`–`0010`)
- [Security & Deployment Hardening](docs/security/README.md)
- [Frontend Architecture](docs/architecture/frontend.md)
- [Inventory Domain, Business Rules & API Spec](docs/modules/inventory/domain-design.md)
- [Template & NuGet Distribution Guide](docs/templates/README.md)

---

## Roadmap

| Milestone | Scope | Status |
| --- | --- | --- |
| **1–2.1** | Repository foundation, Core, Infrastructure, PostgreSQL & SQLite migrations | Done |
| **3–3.1** | Inventory Management module, ledger, concurrency & idempotency | Done |
| **4–4.4** | Identity, JWT/Refresh tokens, RBAC, Inventory auth & API hardening | Done |
| **5.0** | React + TypeScript frontend foundation (`frontend/`) | Done |
| **8–9** | `OpenERPBuilderKit.Templates` NuGet packaging & Trusted Publishing | Done |
| **Next** | Inventory UI screens, Purchasing, Sales/CRM modules, Docker Compose, VS integration | Planned |

See [ROADMAP.md](ROADMAP.md) for the full milestone breakdown.

---

## Contributing & License

Contributions, bug reports, and architecture feedback are welcome!

- [CONTRIBUTING.md](CONTRIBUTING.md)
- [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md)
- [SECURITY.md](SECURITY.md)

Licensed under the [MIT License](LICENSE).
