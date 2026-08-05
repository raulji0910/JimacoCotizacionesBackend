# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

Jimaco Cotizaciones: internal web app that replaces an Excel-based workflow for a hardware-store business (Jimaco). Core purpose: catalog products, record what each provider quoted for them over time, compare providers by price, and flag quotes that have gone stale (past a configurable number of months) so they get re-quoted. Building/sending the final client-facing quotation (with margin) is explicitly out of scope for now.

## Architecture

**Solution layout** (`Jimaco.Cotizaciones.slnx`) — simple N-tier, not Clean Architecture, matching this org's other .NET projects:

- `Jimaco.Cotizaciones.Modelo` — EF Core entities, `AppDbContext`, migrations (`Migraciones/`).
- `Jimaco.Cotizaciones.Negocio` — business logic. `Servicios/` has the real implementations, `Interfaces/` the contracts, `DTOs/` the API-facing shapes. `ServiceCollectionExtensions.AddNegocio()` wires DI.
- `Jimaco.Cotizaciones.Api` — ASP.NET Core Web API. Controllers only call into Negocio services; no business logic here.
- `Jimaco.Cotizaciones.MigracionExcel` — one-time console tool that imports the legacy `COTIZACIONES.xlsx` into the database. Not part of the running app.
- `Jimaco.Cotizaciones.TestUnitarios` — xUnit + Moq + EF Core InMemory.
- `Jimaco.Cotizaciones.Web` — Angular 22 frontend (standalone components, no NgModules).

**Core domain model:** `Producto` and `Proveedor` are joined by `ProductoProveedorPrecio`, which is **append-only** — every time a provider re-quotes a product, a new row is inserted with a new `FechaCotizacion`; existing rows are never overwritten. The "current" price for a (Producto, Proveedor) pair is always the row with the latest `FechaCotizacion`. This history-preserving design is intentional; do not "optimize" it into an update-in-place model.

**Vigencia (staleness) rule** lives in `Jimaco.Cotizaciones.Negocio/Servicios/VigenciaPrecio.cs` as pure static functions (`EsVencido`, `DiasDesde`) taking `hoy` as an explicit parameter — this is what makes it trivially unit-testable without mocking time. `PrecioService` is the only consumer; it injects `TimeProvider` (not `DateTime.Now`) so tests can supply a fixed clock. The configurable threshold (default 3 months) is stored in the `ConfiguracionSistema` key-value table, read via `IConfiguracionService`.

**Pagination:** all list endpoints (`/api/productos`, `/api/proveedores`, `/api/alertas/precios-vencidos`) return `PaginaResultado<T>` (`Negocio/DTOs/PaginaResultado.cs`) — `{ items, total, pagina, tamanoPagina }`, default page size 10, capped at 100 server-side. `ProveedorService` also exposes an unpaged `ListarActivosAsync()` used only to populate the provider `<mat-select>` in the "register price" dialog — don't paginate that one, it needs the full list.

**Auth:** JWT via standard `AddAuthentication().AddJwtBearer()` + `[Authorize]` / `[Authorize(Roles = "Admin")]`. (Note: this org's other .NET projects typically hand-roll a custom `JwtMiddleware`; this project uses the built-in ASP.NET Core JWT bearer handler instead, deliberately, for the tested/standard token-validation and challenge behavior.) Two roles: `Admin`, `Comercial`. On first run with an empty `Usuarios` table, `Program.cs` seeds `admin@jimaco.local` / `Admin123!` as Admin — change this before any real deployment.

**Frontend stack:** Angular 22 + **Angular Material** (M3 theming) + RxJS services, no NgRx. **Not PrimeNG** — PrimeNG went closed-source/commercial in June 2026 mid-project, so the UI was rebuilt on Angular Material to avoid licensing risk. Brand theme is generated from Jimaco's colors (`src/theme-colors.scss`, generated via `ng generate @angular/material:m3-theme --primary-color="#1c6521" --tertiary-color="#7bbb6f"` — regenerate this file the same way if the brand palette changes, don't hand-edit the tonal maps). Logo assets live in `public/` (`logo.png` full version for login, `logo-mark.png` cropped+transparent for the sidenav header).

Angular Material's `<table mat-table>` does **not** auto-stack on mobile. Responsive behavior is hand-rolled globally in `src/styles.scss` (`table.tabla-responsiva` + `@media (max-width: 768px)`, driven by `[attr.data-label]` on each `<td>`) — apply the `tabla-responsiva` class and `data-label` attributes to any new data table.

**Docker Compose topology** (`docker-compose.yml`): `db` (SQL Server 2022) → `api` (applies EF migrations + seeds admin on startup) → `web` (nginx, reverse-proxies `/api/*` to the `api` service so the SPA and API are same-origin, no CORS needed in production). `migracion` is a `profiles: ["tools"]` service — it never starts with `docker compose up`; run it explicitly (see below). All of `.NET` containers run as non-root (`USER $APP_UID`); `web` uses `nginxinc/nginx-unprivileged`.

## Commands

### Backend (.NET 10)
```bash
dotnet build                                                    # whole solution
dotnet test Jimaco.Cotizaciones.TestUnitarios                   # all tests
dotnet test Jimaco.Cotizaciones.TestUnitarios --filter "FullyQualifiedName~VigenciaPrecioTests"   # single class
dotnet test Jimaco.Cotizaciones.TestUnitarios --filter "FullyQualifiedName~ObtenerPreciosPorProductoAsync_OrdenaPorMenorCostoYMarcaMejorPrecio"  # single test

# EF Core migrations (Modelo holds them, Api is the startup project since it has the DbContext registration)
dotnet ef migrations add <Nombre> --project Jimaco.Cotizaciones.Modelo --startup-project Jimaco.Cotizaciones.Api --output-dir Migraciones
```

### Frontend (Angular 22 — requires Node 22.22.3+, NOT the machine's default Node 20.18)
A portable Node 22 lives at `C:\tools\node22b\node-v22.23.2-win-x64` for this reason — prepend it to `PATH` rather than changing the global Node install:
```bash
export PATH="/c/tools/node22b/node-v22.23.2-win-x64:$PATH"
cd Jimaco.Cotizaciones.Web
npm install
npx ng build --configuration development     # dev build, catches template/type errors fast
npx ng build                                  # production build (used by the Docker image)
npx ng serve                                  # dev server against environment.ts's apiUrl (localhost:8080)
```

### Docker (full stack, local)
```bash
docker compose up -d                          # db + api + web
docker compose build api web                  # rebuild after backend/frontend changes
docker compose logs api --tail 50             # api applies migrations + seeds admin on boot; check here first

# One-time Excel migration (reads COTIZACIONES.xlsx from the path in .env's EXCEL_SOURCE_DIR)
docker compose --profile tools build migracion
docker compose --profile tools run --rm migracion
```
`.env` holds `SA_PASSWORD`, `JWT_SECRET`, `EXCEL_SOURCE_DIR` — all local-dev-only defaults, not production secrets.

## Non-obvious gotchas (learned the hard way this project)

- **Console apps don't get environment-variable config for free.** `WebApplication.CreateBuilder()` (used in `Api`) wires `AddEnvironmentVariables()` automatically; a bare `ConfigurationBuilder` (used in `MigracionExcel`) does not — it must be added explicitly or Docker env vars (e.g. `ConnectionStrings__Default`) get silently ignored in favor of the checked-in `appsettings.json`.
- **SQL Server's default collation is case-insensitive.** `CODIGO WO` values in the source Excel appear in inconsistent casing (`PJ-17230` vs `pj-17230`); the migration tool uppercases codes before grouping, otherwise you get unique-index violations on insert even though the in-memory dictionary saw them as distinct keys.
- **Swashbuckle is pinned to 7.2.0**, not latest — Swashbuckle 10.x pulls in Microsoft.OpenApi 2.x, which moved `OpenApiInfo`/`OpenApiSecurityScheme`/etc. out of `Microsoft.OpenApi.Models` and reworked the security-scheme API. Don't bump this without also rewriting the Swagger setup in `Api/Program.cs`.
- **Part of the source Excel is double-UTF-8-encoded** (e.g. "uña" stored as "uÃ±a"). `MigracionExcel/NormalizadorTexto.cs` repairs this reversibly (re-decode as Latin-1 then as UTF-8) — if you see mojibake in migrated data, check there before assuming it's a display bug.
