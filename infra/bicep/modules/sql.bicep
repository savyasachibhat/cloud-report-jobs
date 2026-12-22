@description('Name of the logical SQL server - must be globally unique.')
param sqlServerName string

@description('Name of the database.')
param databaseName string = 'ReportJobsDb'

@description('Region to deploy into.')
param location string

@description('SQL admin login name.')
param adminLogin string

@description('SQL admin password - pass this in at deploy time (az deployment ... --parameters adminPassword=...), never commit a real value.')
@secure()
param adminPassword string

@description('The App Service\'s outbound IP needs a firewall rule to reach this server - passed in from the appService module, or 0.0.0.0 during initial setup to allow all Azure services.')
param allowAzureServices bool = true

resource sqlServer 'Microsoft.Sql/servers@2022-05-01-preview' = {
  name: sqlServerName
  location: location
  properties: {
    administratorLogin: adminLogin
    administratorLoginPassword: adminPassword
    minimalTlsVersion: '1.2'
  }
}

resource allowAzureServicesRule 'Microsoft.Sql/servers/firewallRules@2022-05-01-preview' = if (allowAzureServices) {
  parent: sqlServer
  name: 'AllowAllWindowsAzureIps'
  properties: {
    // The documented special-case rule (0.0.0.0-0.0.0.0) that means "any Azure-hosted resource
    // in any subscription can reach this server" - fine for a portfolio demo where the App
    // Service's own outbound IP isn't static/known in advance; a real production setup would
    // use a VNet service endpoint or private endpoint instead (out of scope here).
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

resource database 'Microsoft.Sql/servers/databases@2022-05-01-preview' = {
  parent: sqlServer
  name: databaseName
  location: location
  sku: {
    // The serverless Gen5 tier is what Azure SQL's free offer applies to (100,000 vCore-seconds
    // and 32GB storage free per month, one database per subscription) - auto-pauses after
    // inactivity, which also means near-zero cost while this isn't actively being demoed.
    name: 'GP_S_Gen5'
    tier: 'GeneralPurpose'
    family: 'Gen5'
    capacity: 1
  }
  properties: {
    autoPauseDelay: 60
    minCapacity: json('0.5')
  }
}

output serverFqdn string = sqlServer.properties.fullyQualifiedDomainName

@secure()
output connectionString string = 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Initial Catalog=${database.name};Persist Security Info=False;User ID=${adminLogin};Password=${adminPassword};MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;'
