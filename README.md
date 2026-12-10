# Campus Events Management System (CEMS)

CEMS is a server-rendered **ASP.NET Core MVC / Razor** application with **ASP.NET Core Identity**,
**Entity Framework Core**, **SQL Server**, project-owned CSS (no CSS or JS framework) and an **xUnit**
test project that runs against a real SQL Server database.

**Live deployment:** https://cems-campus-events.runasp.net

## Repository layout

| Path | Purpose |
| --- | --- |
| `Cems.slnx` | Solution file |
| `src/Cems/` | MVC application (Controllers, Models, Data, Services, ViewModels, Views, wwwroot) |
| `src/Cems/Migrations/` | EF Core migrations (schema history) |
| `tests/Cems.Tests/` | Relational service tests and authenticated HTTP tests |
| `.github/workflows/cems-ci.yml` | CI: restore → build → test (real SQL Server) → publish → artifact |
| `.github/workflows/cems-deploy-monsterasp.yml` | CD: CI gate → checksum → Web Deploy to MonsterASP.NET → smoke test |
| `RTM.md` | Requirements Traceability Matrix (SRS v1.4.0) |
| `scripts/setup-local.ps1` | First-time local setup (user secrets, migration, database) |

## Prerequisites

- .NET SDK 10.0.x (`dotnet --info`) — target framework `net10.0`
- SQL Server LocalDB (installed with Visual Studio) or any SQL Server 2019+
- EF Core CLI: `dotnet tool install --global dotnet-ef`
- Git

## Clone, restore, build, test

```cmd
git clone https://github.com/diegoespinal777/cems-campus-events.git
cd cems-campus-events
dotnet restore Cems.slnx
dotnet build Cems.slnx
dotnet test tests\Cems.Tests\Cems.Tests.csproj
```

Tests create and drop their own GUID-named databases on `(localdb)\MSSQLLocalDB`.
To use another server, set `CEMS_TEST_SQLSERVER` to a connection string whose `Database` is `master`.

## Development configuration (secrets stay out of Git)

Secrets are stored with **user secrets** (`UserSecretsId` in `Cems.csproj`). The quickest path:

```powershell
.\scripts\setup-local.ps1
```

Or manually, from the solution root:

```cmd
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=(localdb)\MSSQLLocalDB;Database=CemsDb;Trusted_Connection=True;TrustServerCertificate=True" --project src\Cems
dotnet user-secrets set "SeedAccounts:Administrator:Email" "admin@cems.test" --project src\Cems
dotnet user-secrets set "SeedAccounts:Administrator:Password" "<choose one>" --project src\Cems
dotnet user-secrets set "SeedAccounts:Organizer:Email" "organizer@cems.test" --project src\Cems
dotnet user-secrets set "SeedAccounts:Organizer:Password" "<choose one>" --project src\Cems
dotnet user-secrets set "SeedAccounts:SecondOrganizer:Email" "organizer2@cems.test" --project src\Cems
dotnet user-secrets set "SeedAccounts:SecondOrganizer:Password" "<choose one>" --project src\Cems
```

| Key | Meaning |
| --- | --- |
| `ConnectionStrings:DefaultConnection` | SQL Server connection (required) |
| `Database:MigrateOnStartup` | Apply pending migrations at startup (`true` in Development) |
| `Seed:Enabled` | Create roles, default Categories and the configured `SeedAccounts:*` |
| `Seed:SampleEvents` | Insert demo Events when the Events table is empty |
| `SeedAccounts:{Administrator,Organizer,SecondOrganizer,Participant}:{Email,Password}` | Classroom accounts |
| `Application:TimeZone` | Application time zone (default `America/Puerto_Rico`, UTC-04:00, no DST) |
| `Diagnostics:EnableFaultEndpoint` | Shows an Administrator-only "trigger test fault" button (safe-error demo) |
| `RateLimiting:AccountPermitLimit` | Login/registration POSTs per minute per client (default 5) |

## Database and application

```cmd
dotnet ef migrations list --project src\Cems
dotnet ef database update --project src\Cems
dotnet run --project src\Cems
```

If `src/Cems/Migrations` does not exist yet (fresh scaffold), create it once and commit it:

```cmd
dotnet ef migrations add InitialCreate --project src\Cems --output-dir Migrations
```

## Roles

- **Participant** — every new account (browse, register, cancel own registrations).
- **Organizer** — granted by an Administrator (create/edit/publish/cancel/delete owned Events, view their registrations).
- **Administrator** — seeded from configuration (Categories, Organizer access, Event oversight and cancellation).

Organizer and Administrator operations are enforced on the server with `[Authorize(Roles = ...)]` plus an
**owner predicate inside the database query**. A foreign or missing Event returns **404**, so the
application does not reveal that another Organizer's Event exists.

## Error handling and security

- Non-Development environments use `UseExceptionHandler("/Home/Error")`: generic message + request id, no stack trace.
- All POST forms are protected by anti-forgery tokens (`AutoValidateAntiforgeryTokenAttribute`).
- Login and account creation are rate limited (HTTP 429).
- HTTP logging records only method, path, status code and duration.
- Registration uses a transaction with an `UPDLOCK, HOLDLOCK` lock on the Event row and a unique
  `(UserId, EventId)` index as a database-level duplicate guard.

## Release and deployment (MonsterASP.NET + MSSQL)

The application is hosted on **MonsterASP.NET** (Windows/IIS, ASP.NET Core 10) with a MonsterASP **MSSQL** database.

1. Push to `main` → **CEMS MonsterASP Deploy** runs **CEMS CI** first (build + tests on a SQL Server container).
2. Only if CI passes, the same ZIP is checksum-verified and published with **Web Deploy**.
3. A smoke test requests `/Events` on the live URL.

GitHub configuration (Settings → Secrets and variables → Actions), values from the MonsterASP Control Panel
→ Websites → site → **Deploy** → *Visual Studio access* (WebDeploy enabled):

| Kind | Name | Example |
| --- | --- | --- |
| Secret | `WEBSITE_NAME` | `site12345` |
| Secret | `SERVER_COMPUTER_NAME` | `https://site12345.siteasp.net:8172` |
| Secret | `SERVER_USERNAME` | `site12345` |
| Secret | `SERVER_PASSWORD` | Web Deploy password |
| Variable | `SITE_URL` | `https://cems-campus-events.runasp.net` |

Application settings live in the MonsterASP website **environment variables**, never in GitHub or in this repository:

| Variable | Value |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__DefaultConnection` | MonsterASP MSSQL connection string |
| `Database__MigrateOnStartup` | `true` |
| `Seed__Enabled` | `false` (after initial setup) |
| `Seed__SampleEvents` | `false` (after initial setup) |
| `SeedAccounts__Administrator__Email` / `__Password` | demo administrator |
| `SeedAccounts__Organizer__Email` / `__Password` | demo organizer |
| `SeedAccounts__SecondOrganizer__Email` / `__Password` | second demo organizer |
| `SeedAccounts__Participant__Email` / `__Password` | demo participant |
| `Diagnostics__EnableFaultEndpoint` | `false` by default; enable only for the bonus demo |
