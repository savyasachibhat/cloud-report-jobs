# Report Jobs — Background Jobs & Scheduling

A report generator built with ASP.NET Core 10, Hangfire, SQL Server, and a small Angular dashboard. This started as project 5 of a backend portfolio and is now also the "evolving app" for a separate [cloud portfolio](../ROADMAP.md) (Milestones 1-6: deploy, managed data, IaC, CI/CD, security, containers) - see "Cloud portfolio additions" below for what's changed and its current (unverified-without-a-real-Azure-account) status.

This is also the first project in the original backend portfolio with a real frontend — background job status is naturally something people want to *watch happen*, which is worth showing visually rather than only through Swagger.

## What was added in the developer-level DevOps pass

A dedicated follow-up pass, after Milestones 1-4's original authoring was already done, that
expanded Milestone 6 and 8 and added quality gates to Milestone 4 - see `ROADMAP.md`'s
"Developer-level DevOps topics" table for the full reasoning behind each item and why this was
scoped at a *developer's* level (build/containerize/deploy/debug your own service), not a
platform-engineer's level (Helm, Operators, service mesh - explicitly out of scope). Kept
separate from the rest of this README on purpose, same reasoning as the backend portfolio's
`08-payments-webhooks`/`10-microservices` production-hardening passes:

- **Docker, done properly** — tool: Docker (multi-stage builds, already in place). Hardened:
  both Dockerfiles now run as non-root (`USER $APP_UID` on the API - Microsoft's own documented
  non-root user baked into every .NET 8+ Linux image, confirmed via the .NET team's blog before
  using it; the frontend's nginx image made fully non-root too, not just its worker processes,
  since port 8080 isn't privileged), both have a real `HEALTHCHECK` hitting an actual `/health`
  endpoint, both lint clean with `hadolint`.
- **Kubernetes basics** — tool: Kubernetes (manifests only - see `k8s/`). Used to deploy the same
  two images as a Deployment + Service + ConfigMap + Secret + Ingress + HorizontalPodAutoscaler -
  the basics list from the gap-check, not Helm/Operators/service mesh. All 8 manifests validated
  offline with `kubeconform` (no cluster needed for that check).
- **Pipeline quality gates** — tools: `dotnet format`, Angular ESLint (via `ng add
  @angular-eslint/schematics`, not hand-written), `irongut/CodeCoverageSummary`, Dependabot,
  `aquasecurity/trivy-action`, SonarCloud. Used to make the CI pipeline actually block a bad
  merge (unformatted code, a lint failure, a coverage regression, a scannable container
  vulnerability, a Sonar-flagged code smell) instead of only running tests.
- **Deployment strategies** — pattern: documented in `.github/workflows/README.md`, no new tool.
  Named what the existing staging-slot swap already is (blue-green), wrote the actual rollback
  command, and noted what changes once Container Apps (Milestone 6) replaces App Service
  (revision-based traffic splitting - real canary deploys, not just an instant swap).
- **Logging & alerting in practice** — tools: Prometheus + Grafana, added *alongside*
  Application Insights, not instead of it (see `infra/monitoring/`). Used because Application
  Insights alone is Azure-only; this is the portable, works-everywhere version of the same
  concept, and the more broadly useful one to actually practice.
- **Git workflow, Linux/shell, networking basics** — no project artifact for these (they aren't
  things you "build"); see "Skills practiced, not built" below for exactly where each one shows
  up in this repo as it stands.

## Skills practiced, not built

Three of the items from the DevOps gap-check aren't project artifacts - they're things this
repo's own construction already exercises, collected here as a reference rather than invented as
a separate toy exercise:

**Git workflow.** This repo's own history (and the cloud portfolio's other repos) is built as:
a feature branch per milestone → a pull request into `main` → a semantic-version git tag on
each milestone's merge commit (`v0.1.0` for Milestone 1, `v0.2.0` for Milestone 2, and so on -
`git tag -a v0.6.0 -m "Milestone 6: containers & orchestration" && git push --tags`). Conflicts,
when they happen, get resolved by rebasing the feature branch onto the latest `main`
(`git fetch origin && git rebase origin/main`) before opening the PR, not by merging `main` into
the feature branch - keeps the history linear and each milestone's diff readable on its own.

**Linux & shell basics.** Every container here is Linux-based (both Dockerfiles, `kind`/AKS
nodes) - `docker exec -it <container> sh`, reading `kubectl logs -f deployment/report-jobs-api`
or `az containerapp logs show`, and the shell commands inside both Dockerfiles themselves
(`apt-get`, `chown`, `sed`) *are* the real-world version of this skill, not a separate exercise.
A few commands worth knowing cold, collected here because they come up constantly working with
this repo specifically:

```bash
docker compose logs -f api              # tail one service's logs
docker exec -it <container-id> sh       # a shell inside a running container
kubectl get pods -w                     # watch pods come up/restart in real time
kubectl describe pod <name>             # why a pod won't start - almost always the real answer
curl -s http://localhost:5119/health    # the same check Docker/Kubernetes run automatically
```

**Networking basics.** `frontend/nginx.conf` (this pass) *is* a reverse proxy - it's the exact
same concept as `10-microservices`' YARP gateway in the backend portfolio, just a different
implementation. The Kubernetes Ingress (`k8s/ingress.yaml`) is a second reverse proxy doing the
same job at the cluster edge instead of inside one container. DNS shows up as Docker Compose's
and Kubernetes' own internal service-name resolution (`api`, `prometheus`, `sqlserver` all
resolve without a real DNS server, by design) - and HTTPS/TLS is the one piece still pending
real verification, deferred to Milestone 1's Azure deployment (App Service/Container Apps both
provision a TLS certificate for a custom domain automatically; nothing in this repo terminates
TLS itself yet).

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
| `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore` | `10.0.1` | DevOps pass: `AddDbContextCheck<AppDbContext>()` for `/health` - a real endpoint for Docker's `HEALTHCHECK` and Kubernetes' liveness/readiness probes to hit |
| `prometheus-net.AspNetCore` | `8.2.1` | DevOps pass: exposes `/metrics` in Prometheus format (`app.MapMetrics()`) - request counts, durations, and in-progress counts, verified live by actually curling the endpoint |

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
| `angular-eslint`, `eslint`, `typescript-eslint` | `20.7.0` / `^9.39.1` / `8.46.4` | DevOps pass: added via `ng add @angular-eslint/schematics@20.7.0` (not hand-written config) - `npm run lint` is now a real CI quality gate |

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
    Dockerfile               # cloud portfolio Milestone 1/6 - hardened (non-root, HEALTHCHECK), hadolint-clean
  frontend/
    src/app/
      models/
      services/
      reports-dashboard/   # the one page: request a report, watch the history table update
    Dockerfile               # cloud portfolio Milestone 6 - multi-stage, nginx, non-root, hadolint-clean
    nginx.conf                # SPA fallback + /api reverse proxy to the backend container
    src/environments/environment.container.ts  # relative /api URL for the nginx-proxied build
docker-compose.yml           # cloud portfolio Milestone 6 - api + frontend + sqlserver + azurite + prometheus + grafana
k8s/                         # cloud portfolio Milestone 6 - see k8s/README.md
infra/                       # cloud portfolio Milestones 1-3, 8 - see each subfolder's own README.md
  bicep/
  terraform/
  monitoring/                 # cloud portfolio Milestone 8 - Prometheus + Grafana, see infra/monitoring/README.md
.github/
  workflows/                  # cloud portfolio Milestone 4 - see .github/workflows/README.md
  dependabot.yml               # cloud portfolio Milestone 4 (quality gates)
```

## Cloud portfolio additions (Milestones 1-4, 6, 8 authored, none yet deployed)

This app is also the subject of a separate [cloud portfolio](../ROADMAP.md) - Azure deployment, managed data, infrastructure-as-code, CI/CD, security, and containers, layered directly onto this repo rather than built as new standalone projects. Everything below was written and validated as far as possible **without an Azure account or Docker**, because neither existed yet at the time - see each piece's own status note for exactly what "validated" means for it:

| Milestone | What was added | Verified | Not yet verified |
|---|---|---|---|
| 1 - Deploy | `backend/Dockerfile`, `backend/.dockerignore` | Follows the standard Microsoft multi-stage .NET pattern; lints clean with `hadolint` | Never run through a real `docker build` - no Docker Desktop on the machine this was written on |
| 2 - Managed data | `Storage/IReportExportStorage` + local-disk and Blob implementations, `GET /api/reports/{id}/export` | Full integration test coverage, including the local-disk code path actually writing and serving a real file | The Blob Storage implementation itself - no Azure account to point it at yet |
| 3 / 3b - IaC | `infra/bicep/`, `infra/terraform/` | `bicep build` and `terraform validate` both pass cleanly (syntax, types, resource schema) | Never deployed - `az deployment group what-if`/`terraform plan` need real Azure credentials, which will likely surface at least one logic mistake these checks can't catch |
| 4 - CI/CD + quality gates | `.github/workflows/ci-cd.yml`, `.github/dependabot.yml` | YAML valid (`actionlint`); `dotnet format`/`npm run lint`/coverage-collection steps all individually run for real on this machine first; deployment-strategy writeup in `.github/workflows/README.md` | Never executed as an actual workflow run - no GitHub secrets/variables, SonarCloud account, or federated credential configured yet |
| 6 - Containers & orchestration | `backend/Dockerfile` + `frontend/Dockerfile` (hardened: non-root, `HEALTHCHECK`), `docker-compose.yml`, `k8s/` (Deployment/Service/ConfigMap/Secret/Ingress/HPA for both API and frontend) | Both Dockerfiles hadolint-clean; the Angular "container" build config verified for real (`npm run build -- --configuration container` + confirmed `apiBaseUrl:"/api"` in the output bundle); all 8 K8s manifests pass `kubeconform` schema validation; a real, caught-before-shipping bug fixed along the way (an Ingress rewrite rule that would have stripped the `/api` prefix the controllers actually need) | Never run through a real `docker build`/`docker compose up`/`kubectl apply` - no Docker, no cluster, on this machine |
| 8 - Monitoring (Prometheus/Grafana half) | `infra/monitoring/` (scrape config, 2 alert rules, Grafana datasource + dashboard provisioning) | The API's `/metrics` endpoint itself verified live (ran the API, curled `/metrics`, confirmed real output) - every PromQL expression in the alerts and dashboard is built against metric names confirmed from that live output, not guessed | Prometheus/Grafana containers themselves never run - the alerts have never actually evaluated against real traffic |

A genuine, found-not-assumed limitation worth repeating from Milestones 1-4 (it recurred twice more during this later pass): an incorrect assumption ("the official nginx image already runs fully as non-root," "`kubectl --dry-run=client` needs no cluster") was caught *before* it shipped, both times, by checking rather than trusting a plausible-sounding recollection - see `frontend/Dockerfile`'s and `k8s/README.md`'s own comments for exactly what was wrong and how it was found.

**A genuine, found-not-assumed limitation worth knowing**: this machine's corporate endpoint protection blocks normal installers (MSI-based `winget` installs failed for similar tooling on other projects in this portfolio set) - but the *standalone* Bicep and Terraform CLI binaries (plain `.exe`/`.zip` downloads, no installer wizard) ran without any issue. That's how `bicep build`/`terraform validate` above were actually run on this machine, despite neither tool being "installed" in the normal sense.

Milestones 5 (Key Vault, Managed Identity, Entra ID) through 8 (observability) still need a real Azure account to even start - see `SETUP-GUIDE.md` in the cloud portfolio root for how to get a personal machine ready to pick this up.
