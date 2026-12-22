# Terraform infra (Cloud Portfolio Milestone 3b)

The same infrastructure as `../bicep`, rewritten in Terraform - done second, deliberately, once the Bicep version's concepts were solid (see the main ROADMAP.md's Strategy section for why both).

## One real, deliberate difference from the Bicep version

Bicep's `main.bicep` assumes the resource group already exists (you run `az group create` yourself first, then deploy into it). This Terraform config creates the resource group itself (`azurerm_resource_group.main`), which is the more typical Terraform pattern - Terraform is usually given the whole lifecycle to own, start to finish, rather than being pointed at a pre-existing scope. Neither approach is "more correct" - it's a real, worth-knowing convention difference between how the two tools are normally used.

## Status: `init` and `validate` both pass, never actually applied

**Verified** (no Azure account needed for either):
- `terraform init` - downloaded the `azurerm` and `random` providers successfully, produced `.terraform.lock.hcl` (committed - pins exact provider versions, same idea as a package-lock.json).
- `terraform validate` - confirms the configuration is syntactically correct and internally consistent (references resolve, types match).

**Not verified**: `terraform plan`/`terraform apply` need real Azure credentials to actually query/create anything, which didn't exist yet when this was written. Same caveat as the Bicep version - `validate` catches syntax mistakes, not "Azure actually rejects this specific combination of settings" mistakes.

## How to deploy (once the Azure account exists)

```powershell
az login   # terraform's azurerm provider picks up this session automatically

cd infra/terraform
terraform init
terraform plan -var="sql_admin_password=$env:SQL_ADMIN_PASSWORD" -out=tfplan
terraform apply tfplan
```

To tear down (see the main ROADMAP.md's cost policy - do this at the end of every session):

```powershell
terraform destroy -var="sql_admin_password=$env:SQL_ADMIN_PASSWORD"
```

`terraform destroy` is the one genuine advantage Terraform has over the Bicep workflow here: Bicep/ARM don't track a deployed resource list the same way, so tearing down means either deleting the resource group directly (`az group delete`, which this portfolio already does regardless) or writing a separate script. Terraform always knows exactly what it created and can remove precisely that.

## Cost notes

Identical resources to the Bicep version - see `../bicep/README.md`'s cost notes, they apply here unchanged.
