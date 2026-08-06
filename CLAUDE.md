# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

Jimaco Cotizaciones: internal web app that replaces an Excel-based workflow for a hardware-store business (Jimaco). Core purpose: catalog products, record what each provider quoted for them over time, compare providers by price, and flag quotes that have gone stale (past a configurable number of months) so they get re-quoted. Building/sending the final client-facing quotation (with margin) is explicitly out of scope for now.

## Repo layout (two repos, one system)

This is the **backend** repo (`JimacoCotizacionesBackend`). The Angular frontend lives in a separate sibling repo, **`JimacoCotizacionesFrontend`**, checked out as a sibling folder (`../Jimaco.Cotizaciones.Web` relative to this repo) — `docker-compose.yml` here builds it from that relative path, so the two repos must be cloned next to each other for `docker compose up` to work. They started as one folder and were split into two repos once GitHub remotes existed; nothing else about the architecture changed.

## Architecture

**Solution layout** (`Jimaco.Cotizaciones.slnx`) — simple N-tier, not Clean Architecture, matching this org's other .NET projects:

- `Jimaco.Cotizaciones.Modelo` — EF Core entities, `AppDbContext`, migrations (`Migraciones/`).
- `Jimaco.Cotizaciones.Negocio` — business logic. `Servicios/` has the real implementations, `Interfaces/` the contracts, `DTOs/` the API-facing shapes. `ServiceCollectionExtensions.AddNegocio()` wires DI.
- `Jimaco.Cotizaciones.Api` — ASP.NET Core Web API. Controllers only call into Negocio services; no business logic here.
- `Jimaco.Cotizaciones.MigracionExcel` — console tool that imports supplier/pricing Excel files into the database. Not part of the running app. Supports **two file formats, auto-detected by sheet names** (`LectorExcelProveedorCotizacion.EsFormatoProveedorCotizacion`, checked in `Program.cs` before dispatching): the original single-sheet historical export (`MigradorHistorico.cs`, collapses to one latest price per Producto+Proveedor pair — that file has years of noisy repeated rows) and the newer two-sheet `Proveedores`/`Cotizaciones` export (`MigradorProveedorCotizacion.cs`, loads **every** valid Cotizaciones row as its own price entry — that file is a short, real quote window, not noise to collapse). Both are idempotent (safe to re-run): they skip a price row if the exact Producto+Proveedor+FechaCotizacion triple already exists, and upsert Productos/Proveedores by key rather than blind-inserting.
- `Jimaco.Cotizaciones.TestUnitarios` — xUnit + Moq + EF Core InMemory.

The Angular frontend (`JimacoCotizacionesFrontend` repo) is standalone components, no NgModules — see that repo's own `CLAUDE.md` for frontend-specific detail.

**Core domain model:** `Producto` and `Proveedor` are joined by `ProductoProveedorPrecio`, which is **append-only** — every time a provider re-quotes a product, a new row is inserted with a new `FechaCotizacion`; existing rows are never overwritten. The "current" price for a (Producto, Proveedor) pair is always the row with the latest `FechaCotizacion`. This history-preserving design is intentional; do not "optimize" it into an update-in-place model.

**Vigencia (staleness) rule** lives in `Jimaco.Cotizaciones.Negocio/Servicios/VigenciaPrecio.cs` as pure static functions (`EsVencido`, `DiasDesde`) taking `hoy` as an explicit parameter — this is what makes it trivially unit-testable without mocking time. `PrecioService` is the only consumer; it injects `TimeProvider` (not `DateTime.Now`) so tests can supply a fixed clock. The configurable threshold (default 3 months) is stored in the `ConfiguracionSistema` key-value table, read via `IConfiguracionService`.

**Pagination:** all list endpoints (`/api/productos`, `/api/proveedores`, `/api/alertas/precios-vencidos`) return `PaginaResultado<T>` (`Negocio/DTOs/PaginaResultado.cs`) — `{ items, total, pagina, tamanoPagina }`, default page size 10, capped at 100 server-side. `ProveedorService` also exposes an unpaged `ListarActivosAsync()` used only to populate the provider `<mat-select>` in the "register price" dialog — don't paginate that one, it needs the full list. `UsuarioService.ListarAsync()` is also intentionally unpaged (small user count expected).

**Auth & roles:** JWT via standard `AddAuthentication().AddJwtBearer()` + `[Authorize]` / `[Authorize(Roles = "Admin")]`. (Note: this org's other .NET projects typically hand-roll a custom `JwtMiddleware`; this project uses the built-in ASP.NET Core JWT bearer handler instead, deliberately, for the tested/standard token-validation and challenge behavior.) Two roles: `Admin`, `Cotizador` (`RolUsuario` enum — persisted as `int`, but **serialized as a JSON string** via a global `JsonStringEnumConverter` registered in `Program.cs`; without it the frontend receives raw numbers and role comparisons silently break — see gotchas below). `UsuariosController` (Admin-only) is the only way to create/edit users beyond the seeded admin; `UsuarioService.ActualizarAsync` refuses to let an admin deactivate or demote themselves (checked by comparing the target id to the caller's `ClaimTypes.NameIdentifier`). Token lifetime is `Jwt:ExpiracionMinutos` (default 480 = 8h); the frontend proactively decodes the JWT `exp` claim and auto-logs-out client-side when it lapses (see frontend repo), on top of the standard server-side `ValidateLifetime`. On first run with an empty `Usuarios` table, `Program.cs` seeds `admin@jimaco.local` / `Admin123!` as Admin — change this before any real deployment.

**Proveedor fields:** `Nombre` (unique, case-insensitive collation) is the real identity key for matching/dedup, but `Nit` is the business-facing identifier users care about, so `ProveedorService` also rejects a duplicate `Nit` on create/update (`NormalizarNit` strips formatting before comparing; throws `InvalidOperationException` → controller maps it to 409). `Telefono`/`Nit`/`Direccion`/`Ciudad` are the real fields, populated by `MigradorProveedorCotizacion` from the `Proveedores` sheet when available and otherwise editable manually via the UI. `Contacto`/`Email` still exist as DB columns (harmless legacy from before the real Excel columns were known) but are **not exposed on any DTO or form** — don't resurrect them without checking with the user first, they were deliberately dropped in favor of the fields that mirror the source spreadsheet. Cross-referencing between the `Proveedores` and `Cotizaciones` sheets is **by exact normalized name** (`NormalizadorTexto.ClaveNormalizada` — uppercase + trim, no fuzzy matching) — a supplier quoted under a slightly different name (e.g. "CODIFER" vs "CODIFER SAS") intentionally becomes two separate `Proveedor` rows rather than being silently merged. Supplier names present in `Cotizaciones` but missing from the `Proveedores` sheet still get a bare record (name only) so their price history isn't dropped.

**Docker Compose topology** (`docker-compose.yml`, lives in this repo): `db` (SQL Server 2022) → `api` (applies EF migrations + seeds admin on startup) → `web` (built from `../Jimaco.Cotizaciones.Web`, nginx reverse-proxies `/api/*` to the `api` service so the SPA and API are same-origin, no CORS needed in production). `migracion` is a `profiles: ["tools"]` service — it never starts with `docker compose up`; run it explicitly (see below). All `.NET` containers run as non-root (`USER $APP_UID`); `web` uses `nginxinc/nginx-unprivileged`.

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

### Docker (full stack, local — requires the frontend repo checked out as `../Jimaco.Cotizaciones.Web`)
```bash
cp .env.example .env                          # first time only, then fill in real values
docker compose up -d                          # db + api + web
docker compose build api web                  # rebuild after backend/frontend changes
docker compose logs api --tail 50             # api applies migrations + seeds admin on boot; check here first

# Excel migration — file lives under .env's EXCEL_SOURCE_DIR, mounted at /data. Format is auto-detected.
docker compose --profile tools build migracion
docker compose --profile tools run --rm migracion "/data/COSTO DE PRODUCTOS_PROVEEDOR.xlsx"
```
Running from Git Bash on Windows: prefix with `MSYS_NO_PATHCONV=1` or the leading `/data/...` arg gets mangled into a bogus Windows path before Docker ever sees it.
`.env` (gitignored — copy from `.env.example`) holds `SA_PASSWORD`, `JWT_SECRET`, `EXCEL_SOURCE_DIR`. The checked-in `.env.example` values are local-dev-only defaults, never production secrets.

## Production deployment (pilot)

Running on an **AWS Lightsail** instance (São Paulo, `sa-east-1`, Ubuntu 22.04 LTS, 4GB/2vCPU plan, static IP), under a fresh AWS account on the 6-month/$200-credit free plan — **remember to move it to a paid AWS plan before the 6 months run out, or the account (and this server) auto-closes.** Repos are cloned as siblings under `/opt/jimaco/` exactly like local dev requires (`Jimaco.Cotizaciones` + `Jimaco.Cotizaciones.Web`).

Production uses **`docker-compose.prod.yml`** as an add-on to the base compose file (never replaces it, so local dev is untouched):
```bash
docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d --build
```
It adds a `caddy` service (automatic HTTPS via Let's Encrypt, config in `Caddyfile` at the repo root) that reverse-proxies everything to `web:8080` — `web`'s own nginx already proxies `/api/*` internally to `api:8080`, so Caddy only needs one upstream. It also overrides `Cors__AllowedOrigins__0` to the public domain.

No custom domain yet for the pilot — using **sslip.io** (`54-232-227-230.sslip.io`, resolves to the static IP automatically, no DNS setup needed, still gets a real Let's Encrypt cert). If Jimaco gets a real domain later, swap the hostname in `Caddyfile` and the CORS override in `docker-compose.prod.yml`, restart `caddy`, done — no code changes.

`db`'s port binds to `127.0.0.1:1433` only (was `0.0.0.0:1433`) so SQL Server is never reachable from outside the host even though Lightsail's own network firewall (separate from the VM, only 22/80/443 open) already blocks it — defense in depth. All three core services have `restart: unless-stopped` so they come back after a host reboot.

Production secrets live in `/opt/jimaco/Jimaco.Cotizaciones/.env` on the server (never committed) — `SA_PASSWORD` and `JWT_SECRET` were generated directly on the server with `openssl rand`, not copied from `.env.example`. **The seeded `admin@jimaco.local` / `Admin123!` account is live on a public HTTPS URL — change that password via the Usuarios screen before real pilot use**, it was only ever meant as a local-dev bootstrap credential.

To redeploy after pushing changes: SSH in, `git pull`, then re-run the `docker compose ... up -d --build` command above (only rebuilds what changed).

**Automated DB backups are not set up yet** — still pending. Until they exist, the production database has no safety net beyond whatever manual backup is taken before risky changes.

**Syncing data from local to production** (used once already, to seed the pilot with the real migrated Excel data instead of re-running the migration tool against production): take a `BACKUP DATABASE` inside the local `jimaco-db` container to a `.bak` file, `docker cp` it out to the host, `scp` it to the server, `docker cp` it into the remote `jimaco-db` container, then on the server: stop the `api` container first (it holds open connections that block the restore), `ALTER DATABASE ... SET SINGLE_USER WITH ROLLBACK IMMEDIATE`, `RESTORE DATABASE ... WITH REPLACE`, `SET MULTI_USER`, restart `api`. The backup's embedded physical file paths (`/var/opt/mssql/data/*.mdf`/`.ldf`) match the container's default data directory on both ends since it's the same image, so no `WITH MOVE` is needed. Remember `MSYS_NO_PATHCONV=1` if doing any of the `docker exec`/`docker cp` steps from Git Bash on Windows (see gotchas below).

## Non-obvious gotchas (learned the hard way this project)

- **Console apps don't get environment-variable config for free.** `WebApplication.CreateBuilder()` (used in `Api`) wires `AddEnvironmentVariables()` automatically; a bare `ConfigurationBuilder` (used in `MigracionExcel`) does not — it must be added explicitly or Docker env vars (e.g. `ConnectionStrings__Default`) get silently ignored in favor of the checked-in `appsettings.json`.
- **Enums need `JsonStringEnumConverter` explicitly** (`Program.cs`, `AddControllers().AddJsonOptions(...)`). Without it, `RolUsuario` serializes as a raw int and deserializes strictly as one too — the frontend sending `"rol": "Cotizador"` (a string, matching the TS union type) gets silently rejected by model binding (400) with no useful error, and any DTO returning the enum shows numbers instead of "Admin"/"Cotizador" in responses. If you add another enum to a DTO, this converter already covers it — no per-DTO work needed.
- **SQL Server's default collation is case-insensitive.** `CODIGO WO` values in the source Excel appear in inconsistent casing (`PJ-17230` vs `pj-17230`); the migration tool uppercases codes before grouping, otherwise you get unique-index violations on insert even though the in-memory dictionary saw them as distinct keys.
- **Swashbuckle is pinned to 7.2.0**, not latest — Swashbuckle 10.x pulls in Microsoft.OpenApi 2.x, which moved `OpenApiInfo`/`OpenApiSecurityScheme`/etc. out of `Microsoft.OpenApi.Models` and reworked the security-scheme API. Don't bump this without also rewriting the Swagger setup in `Api/Program.cs`.
- **Free-text Excel columns will eventually exceed whatever `MaxLength` you picked.** Happened twice already: product descriptions longer than `Producto.Nombre`'s 500 chars, and one `Proveedores` sheet row with `Identificacion` = a full sentence ("Documento de Identificación extranjero...") instead of a NIT, past `Proveedor.Nit`'s 50. Both importers truncate defensively (`Truncar` helper) rather than trust the source data to respect column sizes — do the same for any new free-text field sourced from Excel.
- **Part of the source Excel is double-UTF-8-encoded** (e.g. "uña" stored as "uÃ±a"). `MigracionExcel/NormalizadorTexto.cs` repairs this reversibly (re-decode as Latin-1 then as UTF-8) — if you see mojibake in migrated data, check there before assuming it's a display bug.
