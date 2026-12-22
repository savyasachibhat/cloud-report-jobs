@description('Short, lowercase name used as the base for every resource name below (e.g. "reportjobs"). Combined with a uniqueString suffix since Storage Accounts and SQL Servers need globally-unique names.')
@minLength(3)
@maxLength(15)
param baseName string = 'reportjobs'

@description('Region for most resources.')
param location string = resourceGroup().location

@description('Region for the Static Web App specifically - see staticWebApp.bicep for why this is separate.')
param staticWebAppLocation string = 'centralus'

@description('SQL admin login.')
param sqlAdminLogin string = 'reportjobsadmin'

@secure()
@description('SQL admin password - always pass this explicitly at deploy time, e.g.: az deployment group create ... --parameters sqlAdminPassword="$env:SQL_ADMIN_PASSWORD". Never give this a default value, and never commit a real one.')
param sqlAdminPassword string

@description('App Service Plan SKU - F1 (free) for Milestone 1/code deployment, bumped to B1+ once Milestone 6 moves to a custom container.')
param appServicePlanSku string = 'F1'

@description('Extra deployment slots beyond production - empty until Milestone 4 adds ["staging"].')
param additionalSlotNames array = []

var uniqueSuffix = uniqueString(resourceGroup().id)
var storageAccountName = toLower('${baseName}st${uniqueSuffix}')
var sqlServerName = toLower('${baseName}-sql-${uniqueSuffix}')
var planName = '${baseName}-plan'
var webAppName = '${baseName}-api-${uniqueSuffix}'
var staticWebAppName = '${baseName}-web-${uniqueSuffix}'

module storage 'modules/storage.bicep' = {
  name: 'storageDeploy'
  params: {
    storageAccountName: storageAccountName
    location: location
  }
}

module sql 'modules/sql.bicep' = {
  name: 'sqlDeploy'
  params: {
    sqlServerName: sqlServerName
    location: location
    adminLogin: sqlAdminLogin
    adminPassword: sqlAdminPassword
  }
}

module appService 'modules/appService.bicep' = {
  name: 'appServiceDeploy'
  params: {
    planName: planName
    webAppName: webAppName
    location: location
    skuName: appServicePlanSku
    sqlConnectionString: sql.outputs.connectionString
    blobStorageConnectionString: storage.outputs.connectionString
    additionalSlotNames: additionalSlotNames
  }
}

module staticWebApp 'modules/staticWebApp.bicep' = {
  name: 'staticWebAppDeploy'
  params: {
    name: staticWebAppName
    location: staticWebAppLocation
  }
}

output apiUrl string = 'https://${appService.outputs.defaultHostName}'
output frontendUrl string = 'https://${staticWebApp.outputs.defaultHostname}'
output sqlServerFqdn string = sql.outputs.serverFqdn
output storageAccountName string = storage.outputs.storageAccountName
