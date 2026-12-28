# CI/CD workflow (Cloud Portfolio Milestone 4)

`ci-cd.yml`: build + test both the API and the Angular frontend on every push/PR, deploy to a staging slot on every push to `main`, then a separate manual-approval job swaps staging into production.

## Status: written, never run

This has never executed - no GitHub repo secrets/variables exist yet (there's no Azure subscription to point them at), and the workflow hasn't been pushed anywhere with Actions enabled. **Expect to debug this for real the first time it runs** - action version pins, exact input names, and the OIDC federated-credential setup below are all things that are easy to get subtly wrong and won't be caught until GitHub Actions actually tries to execute the YAML.

## Why OIDC instead of a service principal secret

The older, more commonly-seen pattern is: create a service principal, put its password in a `AZURE_CREDENTIALS` GitHub secret, done. That works, but it's a long-lived secret sitting in GitHub that has to be manually rotated and can leak. OIDC federated credentials instead let GitHub Actions prove its identity to Azure per-run, with no password ever stored anywhere - Azure trusts tokens issued by GitHub for this specific repo/branch. More setup once, nothing to rotate afterward.

## One-time setup (do this once the Azure account + an app registration exist)

```powershell
# 1. Create an app registration (or reuse one) and a service principal for it
az ad app create --display-name "reportjobs-github-actions"
# note the appId from the output - that's AZURE_CLIENT_ID below
az ad sp create --id <appId>

# 2. Give it Contributor on the resource group (not the whole subscription - least privilege)
az role assignment create `
  --assignee <appId> `
  --role Contributor `
  --scope /subscriptions/<subscription-id>/resourceGroups/rg-reportjobs

# 3. Create the federated credential - this is what lets GitHub Actions authenticate with no
#    secret at all, scoped to this specific repo and branch
az ad app federated-credential create `
  --id <appId> `
  --parameters '{\"name\":\"github-main-branch\",\"issuer\":\"https://token.actions.githubusercontent.com\",\"subject\":\"repo:<your-github-username>/cloud-report-jobs:ref:refs/heads/main\",\"audiences\":[\"api://AzureADTokenExchange\"]}'
```

## GitHub repo configuration needed (Settings -> Secrets and variables -> Actions)

| Name | Type | Value |
|---|---|---|
| `AZURE_CLIENT_ID` | Secret | The `appId` from step 1 above |
| `AZURE_TENANT_ID` | Secret | `az account show --query tenantId -o tsv` |
| `AZURE_SUBSCRIPTION_ID` | Secret | `az account show --query id -o tsv` |
| `AZURE_STATIC_WEB_APPS_API_TOKEN` | Secret | From the Static Web App resource's "Manage deployment token" in the Azure Portal, once it's been deployed via Bicep/Terraform |
| `AZURE_WEBAPP_NAME` | Variable (not secret - it's not sensitive) | The API's App Service name, e.g. `reportjobs-api-<suffix>` from the Bicep/Terraform output |
| `AZURE_RESOURCE_GROUP` | Variable | `rg-reportjobs` |

## GitHub Environments (Settings -> Environments)

Create two environments, `staging` and `production`. On `production` specifically, add a **required reviewer** (yourself) - this is what makes `promote-to-production` actually pause and wait for a manual approval click before swapping staging into production, rather than deploying straight through. Without this step, the environment name in the YAML is just a label; the approval gate doesn't exist until you configure it here.

## Quality gates (added later, alongside the rest of the "developer-level DevOps topics" pass)

Four new required checks, all real gates (they fail the run, not just print a warning that's easy to ignore) - `deploy-staging` now `needs` all of these in addition to `build-and-test`:

| Check | What it catches | Verified on this machine before being wired into CI |
|---|---|---|
| `dotnet format --verify-no-changes` | Inconsistent C# formatting | Yes - ran it directly, exit code 0 on the current code |
| Angular ESLint (`npm run lint`) | Frontend lint issues, unused code, Angular-specific anti-patterns | Yes - added via `ng add @angular-eslint/schematics@20.7.0` (not hand-written config), ran it directly: "All files pass linting" |
| Code coverage threshold (`irongut/CodeCoverageSummary`) | A new change that drops test coverage | Coverage collection itself verified (`dotnet test --collect:"XPlat Code Coverage"` produces a real `coverage.cobertura.xml`, confirmed ~36% line-rate at the time this was added - the `30 60` threshold is set from that real number, not a guess) - the GitHub Action step itself is untested outside a real workflow run |
| Trivy container scan (`aquasecurity/trivy-action`) | Known CRITICAL/HIGH vulnerabilities (with an available fix) in either Docker image | Not run - needs a real `docker build`, which needs Docker (see the main README) |
| SonarCloud analysis (`dotnet-sonarscanner`) | Code smells, duplicated code, security hotspots | Not run - needs a real SonarCloud account/project/org, none of which exist yet |

Additional GitHub repo configuration needed for these (same Settings -> Secrets and variables -> Actions page as the table above):

| Name | Type | Value |
|---|---|---|
| `SONAR_TOKEN` | Secret | A SonarCloud user token, generated from your SonarCloud account's security settings |
| `SONAR_ORGANIZATION` | Variable | Your SonarCloud organization key |
| `SONAR_PROJECT_KEY` | Variable | The project key SonarCloud assigns when you first import this repo |

Also added: `.github/dependabot.yml` (nuget, npm, github-actions, and both Dockerfiles) - opens a PR automatically for outdated/vulnerable dependencies. This only activates once pushed to a real GitHub repo with Dependabot enabled; the schema itself needs no secrets and isn't something `actionlint`/local tooling can validate (it's not a workflow file), so it's written directly against GitHub's documented, stable `dependabot.yml` v2 schema rather than verified by a tool here.

## Deployment strategies

What's already here, and what each piece actually is in standard deployment-strategy terms:

- **The staging slot + manual-approval swap (`deploy-staging` → `promote-to-production`)** is a form of **blue-green deployment**: staging ("green") is deployed and can be smoke-tested while production ("blue") keeps serving real traffic unaffected, and `az webapp deployment slot swap` is an near-instantaneous cutover, not a gradual rollout - the opposite of these pod-by-pod, min-downtime details.
- **Rollback**: App Service slot swaps are themselves the rollback mechanism - swapping again, staging↔production, in the other direction restores the previous version just as fast as the original swap. `az webapp deployment slot swap --slot production --target-slot staging` immediately after a bad promotion is the drill; this hasn't been rehearsed for real yet (no App Service deployed to rehearse it against), but it's the same single command either direction, not a separate procedure to get right under pressure.
- **Environment promotion** (dev → staging → prod) here is two real environments (`staging`, `production` - see GitHub Environments above), not three; "dev" is a developer's own `dotnet run`/`ng serve` or the local `docker compose up` (see main README), never actually deployed to Azure at all.
- **Once Milestone 6's Container Apps migration happens**, the deployment strategy changes meaningfully: Container Apps' own **revision** model natively supports traffic-splitting between an old and new revision (e.g. 90%/10%, a real **canary** rollout, gradually shifting traffic rather than App Service's all-at-once slot swap) - `az containerapp revision set-active`/`az containerapp ingress traffic set` is the rollback equivalent there, shifting traffic back to the previous revision, which never actually stopped running. Not written yet, since Container Apps itself isn't deployed yet - noted here so the plan is traceable, not because the commands exist anywhere in this repo today.
