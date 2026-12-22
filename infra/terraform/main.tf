# Terraform re-implementation of ../bicep's resources (Milestone 3b) - same infrastructure,
# different tool. One deliberate, idiomatic difference from the Bicep version: Bicep assumed the
# resource group already existed (created via `az group create` before deploying); Terraform
# owns the resource group's whole lifecycle itself, which is the more typical Terraform pattern.

resource "random_string" "suffix" {
  length  = 8
  special = false
  upper   = false
}

resource "azurerm_resource_group" "main" {
  name     = "rg-${var.base_name}"
  location = var.location
}

# --- Storage (report export CSVs) ---

resource "azurerm_storage_account" "main" {
  name                            = "${var.base_name}st${random_string.suffix.result}"
  resource_group_name             = azurerm_resource_group.main.name
  location                        = azurerm_resource_group.main.location
  account_tier                    = "Standard"
  account_replication_type        = "LRS"
  account_kind                    = "StorageV2"
  min_tls_version                 = "TLS1_2"
  allow_nested_items_to_be_public = false
}

resource "azurerm_storage_container" "report_exports" {
  name                  = "report-exports"
  storage_account_id    = azurerm_storage_account.main.id
  container_access_type = "private"
}

# --- SQL (serverless, free-offer-eligible) ---

resource "azurerm_mssql_server" "main" {
  name                         = "${var.base_name}-sql-${random_string.suffix.result}"
  resource_group_name          = azurerm_resource_group.main.name
  location                     = azurerm_resource_group.main.location
  version                      = "12.0"
  administrator_login          = var.sql_admin_login
  administrator_login_password = var.sql_admin_password
  minimum_tls_version          = "1.2"
}

resource "azurerm_mssql_firewall_rule" "allow_azure_services" {
  name             = "AllowAllWindowsAzureIps"
  server_id        = azurerm_mssql_server.main.id
  start_ip_address = "0.0.0.0"
  end_ip_address   = "0.0.0.0"
}

resource "azurerm_mssql_database" "main" {
  name                        = "ReportJobsDb"
  server_id                   = azurerm_mssql_server.main.id
  sku_name                    = "GP_S_Gen5_1"
  min_capacity                = 0.5
  auto_pause_delay_in_minutes = 60
}

# --- App Service (API) ---

resource "azurerm_service_plan" "main" {
  name                = "${var.base_name}-plan"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  os_type             = "Linux"
  sku_name            = var.app_service_plan_sku
}

locals {
  common_app_settings = {
    ASPNETCORE_ENVIRONMENT                 = "Production"
    "ConnectionStrings__DefaultConnection" = local.sql_connection_string
    "BlobStorage__ConnectionString"        = azurerm_storage_account.main.primary_connection_string
    WEBSITES_PORT                          = "8080"
  }

  sql_connection_string = "Server=tcp:${azurerm_mssql_server.main.fully_qualified_domain_name},1433;Initial Catalog=${azurerm_mssql_database.main.name};Persist Security Info=False;User ID=${var.sql_admin_login};Password=${var.sql_admin_password};MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;"
}

resource "azurerm_linux_web_app" "api" {
  name                = "${var.base_name}-api-${random_string.suffix.result}"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  service_plan_id     = azurerm_service_plan.main.id
  https_only          = true

  site_config {
    always_on = var.app_service_plan_sku != "F1"
    application_stack {
      dotnet_version = "10.0"
    }
  }

  app_settings = local.common_app_settings
}

resource "azurerm_linux_web_app_slot" "slots" {
  for_each       = var.additional_slot_names
  name           = each.value
  app_service_id = azurerm_linux_web_app.api.id

  site_config {
    application_stack {
      dotnet_version = "10.0"
    }
  }

  app_settings = merge(local.common_app_settings, { ASPNETCORE_ENVIRONMENT = "Staging" })
}

# --- Static Web App (frontend) ---

resource "azurerm_static_web_app" "frontend" {
  name                = "${var.base_name}-web-${random_string.suffix.result}"
  resource_group_name = azurerm_resource_group.main.name
  location            = var.static_web_app_location
  sku_tier            = "Free"
  sku_size            = "Free"
}
