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
