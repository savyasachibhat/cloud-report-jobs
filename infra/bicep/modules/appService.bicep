@description('Name of the App Service Plan.')
param planName string

@description('Name of the Web App (API) - becomes part of the default URL, <name>.azurewebsites.net.')
param webAppName string

@description('Region to deploy into.')
param location string

@description('F1 (Free) works for code-based deployment; B1 or higher is needed once Milestone 6 switches this to a custom container.')
@allowed(['F1', 'B1', 'B2'])
param skuName string = 'F1'

@description('SQL connection string - passed in from the sql module\'s output, kept out of source control.')
@secure()
param sqlConnectionString string

@description('Blob Storage connection string - passed in from the storage module\'s output. Empty means the app falls back to local-disk exports (see Program.cs), which only matters for dev, never for a real deployment.')
@secure()
param blobStorageConnectionString string

@description('Deployment slot names beyond the default production slot - Milestone 4 adds a "staging" slot here for the CI/CD pipeline to deploy to before swapping into production.')
param additionalSlotNames array = []

resource plan 'Microsoft.Web/serverfarms@2022-03-01' = {
  name: planName
  location: location
  sku: {
    name: skuName
  }
  kind: 'linux'
  properties: {
    reserved: true // required for Linux plans
  }
}

resource webApp 'Microsoft.Web/sites@2022-03-01' = {
  name: webAppName
  location: location
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    siteConfig: {
      // Code-based deployment for Milestone 1 - Milestone 6 changes this to
      // `linuxFxVersion: 'DOCKER|<registry>/<image>:<tag>'` once the container story is in place.
      linuxFxVersion: 'DOTNETCORE|10.0'
      alwaysOn: skuName != 'F1' // the Free tier doesn't support Always On at all
      appSettings: [
        { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
        { name: 'ConnectionStrings__DefaultConnection', value: sqlConnectionString }
        { name: 'BlobStorage__ConnectionString', value: blobStorageConnectionString }
        { name: 'WEBSITES_PORT', value: '8080' }
      ]
    }
  }
}

resource slots 'Microsoft.Web/sites/slots@2022-03-01' = [for slotName in additionalSlotNames: {
  parent: webApp
  name: slotName
  location: location
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      appSettings: [
        { name: 'ASPNETCORE_ENVIRONMENT', value: 'Staging' }
        { name: 'ConnectionStrings__DefaultConnection', value: sqlConnectionString }
        { name: 'BlobStorage__ConnectionString', value: blobStorageConnectionString }
        { name: 'WEBSITES_PORT', value: '8080' }
      ]
    }
  }
}]

output webAppName string = webApp.name
output defaultHostName string = webApp.properties.defaultHostName
