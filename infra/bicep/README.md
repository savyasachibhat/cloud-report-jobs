# Bicep infra (Cloud Portfolio Milestones 1-3)

Provisions everything the API + frontend need: an App Service Plan + Linux Web App (API), a Static Web App (Angular frontend), an Azure SQL Server + Database (serverless, free-offer-eligible), and a Storage Account + Blob container (report exports).

## Status: compiles cleanly, never actually deployed

**Verified**: `bicep build main.bicep` compiles with zero errors/warnings (confirmed with the standalone `bicep.exe` CLI - see the main repo's notes on how that was obtained without an installer). This means the syntax, types, and resource schema references are all valid.

**Not verified**: nothing here has ever been deployed against a real Azure subscription (none existed yet when this was written). `bicep build` catches syntax/schema mistakes, not logic mistakes that only show up at deploy time - things like a SKU combination Azure actually rejects, a region that doesn't support one of these resource types, or a subtle app-setting the API actually needs that isn't wired through yet. **Treat this as a strong first draft, not a guarantee** - the first real `az deployment group create` is likely to surface at least one thing that needs a small fix.

## How to deploy (once the Azure account from SETUP-GUIDE.md exists)

```powershell
az group create --name rg-reportjobs --location eastus

az deployment group create `
  --resource-group rg-reportjobs `
  --template-file main.bicep `
  --parameters sqlAdminPassword="$(Read-Host -AsSecureString 'SQL admin password' | ConvertFrom-SecureString -AsPlainText)"
```

(Or just set `$env:SQL_ADMIN_PASSWORD` first and pass `--parameters sqlAdminPassword=$env:SQL_ADMIN_PASSWORD` - either way, never type the password as a literal in a command you might paste into a saved script.)

Useful to run **before** the real deploy, to catch logic mistakes without actually creating anything:

```powershell
az deployment group what-if --resource-group rg-reportjobs --template-file main.bicep --parameters sqlAdminPassword=...
```

## Cost notes

- App Service Plan: `F1` (Free) by default - zero cost, but can't run a custom container (that's why Milestone 1 deploys code directly, not a Docker image; Milestone 6 bumps this to `B1` when it switches to a container).
- SQL Database: serverless `GP_S_Gen5`, auto-pauses after 60 minutes idle - this is the SKU Azure's SQL free offer applies to (100,000 vCore-seconds + 32GB/month, one database per subscription).
- Storage Account: `Standard_LRS` - cheapest replication tier; Blob Storage's free-forever allowance (5GB) comfortably covers CSV report exports.
- Static Web App: `Free` tier - 100GB bandwidth/month.

None of this is "free no matter what" - it's "free at the usage levels this portfolio will ever hit." Still tear down the resource group at the end of each session (`az group delete --name rg-reportjobs`) per the main ROADMAP.md's cost policy.

## Known gaps, intentional for now

- `sql.bicep`'s firewall rule allows any Azure-hosted resource (`0.0.0.0-0.0.0.0`, Azure's documented "allow Azure services" special case) - fine for a demo, not how a real production setup would restrict database access (a VNet or private endpoint would be the real answer, out of scope here).
- The SQL and Blob Storage connection strings flow into the Web App as plain app settings. **This is exactly what Milestone 5 replaces** with Key Vault references + Managed Identity - don't be surprised that this looks "insecure" right now, it's the deliberate "before" half of that milestone's story.
- No custom domain / SSL cert setup - the default `*.azurewebsites.net` / `*.azurestaticapps.net` URLs are enough for a portfolio demo.
