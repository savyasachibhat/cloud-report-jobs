# Report Jobs — Background Jobs & Scheduling

A report generator built with ASP.NET Core 10, Hangfire, SQL Server, and a small Angular dashboard. This started as project 5 of a backend portfolio and is now also the "evolving app" for a separate [cloud portfolio](../ROADMAP.md) (Milestones 1-6: deploy, managed data, IaC, CI/CD, security, containers) - see "Cloud portfolio additions" below for what's changed and its current (unverified-without-a-real-Azure-account) status.

This is also the first project in the original backend portfolio with a real frontend — background job status is naturally something people want to *watch happen*, which is worth showing visually rather than only through Swagger.

## What this project shows

- **Fire-and-forget jobs.** `POST /api/reports` returns right away with status `Pending`; the actual report runs on a background worker thread, not on the request.
- **A recurring job.** A daily sales summary (`daily-sales-summary`) is registered on startup with a cron schedule and runs automatically — no user action needed. You can trigger it manually from the Hangfire dashboard's "Trigger now" button for a demo.
- **Scheduled (delayed) jobs.** `POST /api/reports/schedule` runs a report at a specific future time instead of immediately.
- **Real retries, not simulated randomness.** A report can be asked to fail a controlled number of times before succeeding (`simulateFailuresBeforeSuccess`), so a demo can reliably show either outcome on demand: "recovered after retrying" or "gave up after exhausting all attempts" — instead of hoping bad luck happens to strike during a demo.
- **Hangfire's retry mechanism, but our own "give up" decision.** Hangfire's `[AutomaticRetry]` is just what re-runs the job method after a delay. Deciding a report has failed *permanently* (and recording that) is this project's own code, decoupled from Hangfire's internal retry bookkeeping — see `ReportProcessor` for why.
- **A live dashboard.** The Angular frontend polls for status every 2 seconds, so a report visibly moves from Pending → Processing → Completed/Failed without refreshing the page. Hangfire's own dashboard (`/hangfire`) is also available for the "ops" view of the same jobs.

## Two real problems found while building this (and how they were fixed)

**1. Hangfire connects to the database before the app gets a chance to create it.** Unlike EF Core's `DbContext` (which only connects when actually queried), Hangfire's SQL Server storage connects and installs its own schema the moment it's configured — which happens during service registration, *before* this project's own migration step would otherwise run. On a brand-new database, Hangfire's connection failed outright. The fix: run the database migration manually, directly, before `AddHangfire(...)` is ever called — not after the app has started serving requests.

**2. The usual "swap the provider for tests" trick doesn't work for Hangfire.** Every other project in this portfolio swaps a real backend for an in-memory one *after* the host is built, inside a test factory's `ConfigureServices`. That doesn't work here, because Hangfire's storage is already connected by the time a test factory gets a chance to intervene. The fix: branch on the ASP.NET Core *environment* instead, once, directly in `Program.cs` — the `Testing` environment (set by the test factory) gets fully in-memory EF Core and Hangfire storage from the start; everything else gets the real SQL Server-backed versions. A related discovery: Hangfire's retry delays are hardcoded by default, so a test proving retry behavior would otherwise sit through real backoff delays — those are also environment-aware now (near-instant in tests, realistic backoff in production), configured as one global retry filter instead of a `[AutomaticRetry]` attribute per job method.

**3. (Found while adding the cloud portfolio's export tests) Every integration test class spins up its own real Hangfire in-memory server - and xUnit runs different test classes in parallel by default.** Adding a second Hangfire-heavy test class (`ReportExportTests`) made the *existing* test suite start failing, intermittently and then consistently, with reports that normally complete in under a second timing out after 10-20 seconds. Confirmed the cause directly: the same tests passed reliably in isolation (one test class at a time) and only failed when run together, with multiple Hangfire worker threads competing for the same CPU. The fix wasn't a bigger timeout (that just delays the same problem) - it was `[assembly: CollectionBehavior(DisableTestParallelization = true)]`, which makes every test class in this suite run sequentially instead of fighting each other for Hangfire's worker threads. Worth knowing for any future project that adds more than one Hangfire (or similarly resource-heavy) integration test class.

## Running locally

You need the .NET 10 SDK, Node.js/npm, and SQL Server LocalDB (no setup needed — Hangfire and this project's own tables share the same database automatically).

**Backend:**
```bash
cd backend/src/ReportJobs.Api
dotnet run
```
Swagger: `http://localhost:5611/swagger`. Hangfire's own dashboard: `http://localhost:5611/hangfire` (deliberately left open with no login — this is a local demo, not a production deployment).

**Frontend** (in a second terminal):
```bash
cd frontend
npm install
npm start
```
Dashboard: `http://localhost:4200`.

## API

| Method | Route | What it does |
|---|---|---|
| POST | `/api/reports` | Enqueue a report to run now |
| POST | `/api/reports/schedule` | Schedule a report to run at a future UTC time |
| GET | `/api/reports` | List the 50 most recent reports |
| GET | `/api/reports/{id}` | Get one report's status |
| GET | `/api/reports/{id}/export` | Cloud portfolio Milestone 2: export the report's underlying sales as a CSV, return a (short-lived, signed) download URL |

`CreateReportRequest` / `ScheduleReportRequest` take `reportType` (`DailySummary` or `WeeklySummary`) and `simulateFailuresBeforeSuccess` (0-3; 3 or more exhausts all attempts and ends in `Failed`).

## Tests

```bash
cd backend
dotnet test
```

10 tests: the original 6 (normal completion, recovering after simulated failures, permanently failing after exhausting attempts, a scheduled (delayed) report, 404 for an unknown id, and list ordering) plus 4 for the cloud portfolio's export feature (before-completion rejection, a full export-then-download round trip producing a real CSV, idempotent re-export, 404 for an unknown report). These run with the `Testing` environment — fully in-memory EF Core and Hangfire storage, real background processing and real retries, just not backed by SQL Server — and the whole suite now runs sequentially (see "problem 3" above) rather than in parallel, which is slightly slower wall-clock but actually reliable.

The frontend has a couple of basic component tests (`npm test` from `frontend/`); the real verification for the UI was running it against the live backend and watching report status update across all four states.

## Tools, packages & software

**Software & runtime**

| Item | Version | Why it's used |
|---|---|---|
| .NET SDK / ASP.NET Core | `net10.0` | Builds and runs the Web API and Hangfire background server |
| SQL Server LocalDB | Local dev | Stores both report records and Hangfire's job/schedule tables |
| Node.js / npm | Local dev | Installs dependencies and runs the Angular dashboard |
| `dotnet-ef` (local tool) | `10.0.1` | Creates and applies database migrations for this repo only (see `dotnet-tools.json`) |

**Backend packages**

| Package | Version | Why it's used |
|---|---|---|
| `Azure.Storage.Blobs` | `12.26.0` | Cloud portfolio Milestone 2: uploads CSV exports and generates signed (SAS) download URLs when a Blob Storage connection string is configured |
| `Hangfire.AspNetCore` | `1.8.25` | Runs background, delayed, and recurring jobs and hosts the `/hangfire` dashboard |
| `Hangfire.SqlServer` | `1.8.25` | Persists Hangfire jobs in SQL Server so queued work survives restarts |
| `Hangfire.InMemory` | `1.0.0` | Swaps in memory-backed job storage during the `Testing` environment |
| `Microsoft.EntityFrameworkCore.SqlServer` | `10.0.1` | Connects Entity Framework Core to SQL Server |
| `Microsoft.EntityFrameworkCore.InMemory` | `10.0.1` | Used by `Program.cs` in the `Testing` environment so tests need no SQL Server |
| `Microsoft.EntityFrameworkCore.Design` | `10.0.1` | Lets `dotnet-ef` generate migrations from our C# models |
| `Swashbuckle.AspNetCore` | `11.0.1` | Serves Swagger UI for enqueueing and inspecting reports |
| `System.Security.Cryptography.Pkcs` | `9.0.23` | Explicit version pin for cryptographic support needed by SQL Server libraries |

**Frontend packages (`frontend/`)**

| Package | Version | Why it's used |
|---|---|---|
| `@angular/*` (`common`, `compiler`, `core`, `forms`, `platform-browser`, `router`) | `^20.3.0` | Builds the live reports dashboard UI |
| `rxjs` | `~7.8.0` | Handles polling every 2 seconds and async HTTP responses in Angular |
| `zone.js` | `~0.15.0` | Drives Angular's automatic UI change detection |
| `tslib` | `^2.3.0` | Shared runtime helper functions generated by TypeScript |
| `@angular/cli`, `@angular/build`, `@angular/compiler-cli` | `^20.3.x` | Dev server, compiler, and production build tooling |
| `typescript` | `~5.9.2` | Type-safe frontend code |
| `jasmine-core`, `karma`, `karma-chrome-launcher`, `karma-coverage`, `karma-jasmine`, `karma-jasmine-html-reporter`, `@types/jasmine` | Standard Angular dev deps | Runs Angular component tests in Chrome with coverage |

**Backend testing packages**

| Package | Version | Why it's used |
|---|---|---|
| `xunit` | `2.9.3` | Runs integration tests covering normal, retried, failed, and scheduled jobs |
| `xunit.runner.visualstudio` | `3.1.4` | Lets `dotnet test` and Visual Studio discover and run xUnit tests |
| `Microsoft.NET.Test.Sdk` | `17.14.1` | Core test runner platform used by `dotnet test` |
| `Microsoft.AspNetCore.Mvc.Testing` | `10.0.1` | Boots the real API in the `Testing` environment |
| `Microsoft.EntityFrameworkCore.InMemory` | `10.0.1` | Replaces SQL Server during tests |
| `Hangfire.InMemory` | `1.0.0` | Runs real Hangfire job execution and retries without SQL Server |
| `coverlet.collector` | `6.0.4` | Collects code coverage data when running tests |

## Folder structure

```
05-report-jobs/
  backend/
    ReportJobs.slnx
    dotnet-tools.json
    src/ReportJobs.Api/
      Controllers/
      Data/               # DbContext, seeder, migrations
      Jobs/                # ReportProcessor - the one place that runs a report
      Models/
        Entities/
        Dtos/
      Storage/              # IReportExportStorage - local-disk vs Blob Storage (cloud portfolio Milestone 2)
    tests/ReportJobs.Tests/
      Integration/
    Dockerfile               # cloud portfolio Milestone 1/6 - not yet verified with a real `docker build`
  frontend/
    src/app/
      models/
      services/
      reports-dashboard/   # the one page: request a report, watch the history table update
infra/                       # cloud portfolio Milestones 1-3 - see infra/bicep/README.md and infra/terraform/README.md
  bicep/
  terraform/
.github/workflows/            # cloud portfolio Milestone 4 - see .github/workflows/README.md
```

## Cloud portfolio additions (Milestones 1-4 authored, none yet deployed)

This app is also the subject of a separate [cloud portfolio](../ROADMAP.md) - Azure deployment, managed data, infrastructure-as-code, CI/CD, security, and containers, layered directly onto this repo rather than built as new standalone projects. Everything below was written and validated as far as possible **without an Azure account**, because none existed yet at the time - see each piece's own status note for exactly what "validated" means for it:

| Milestone | What was added | Verified | Not yet verified |
|---|---|---|---|
| 1 - Deploy | `backend/Dockerfile`, `backend/.dockerignore` | Follows the standard Microsoft multi-stage .NET pattern | Never run through a real `docker build` - no Docker Desktop on the machine this was written on |
| 2 - Managed data | `Storage/IReportExportStorage` + local-disk and Blob implementations, `GET /api/reports/{id}/export` | Full integration test coverage, including the local-disk code path actually writing and serving a real file | The Blob Storage implementation itself - no Azure account to point it at yet |
| 3 / 3b - IaC | `infra/bicep/`, `infra/terraform/` | `bicep build` and `terraform validate` both pass cleanly (syntax, types, resource schema) | Never deployed - `az deployment group what-if`/`terraform plan` need real Azure credentials, which will likely surface at least one logic mistake these checks can't catch |
| 4 - CI/CD | `.github/workflows/ci-cd.yml` | YAML is syntactically valid and follows the documented `azure/login` + OIDC pattern | Never executed - no GitHub secrets/variables or federated credential configured yet (see `.github/workflows/README.md`) |

**A genuine, found-not-assumed limitation worth knowing**: this machine's corporate endpoint protection blocks normal installers (MSI-based `winget` installs failed for similar tooling on other projects in this portfolio set) - but the *standalone* Bicep and Terraform CLI binaries (plain `.exe`/`.zip` downloads, no installer wizard) ran without any issue. That's how `bicep build`/`terraform validate` above were actually run on this machine, despite neither tool being "installed" in the normal sense.

Milestones 5 (Key Vault, Managed Identity, Entra ID) through 8 (observability) still need a real Azure account to even start - see `SETUP-GUIDE.md` in the cloud portfolio root for how to get a personal machine ready to pick this up.
