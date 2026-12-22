@description('Name of the storage account - must be globally unique, lowercase, 3-24 chars, no hyphens.')
param storageAccountName string

@description('Region to deploy into.')
param location string

@description('Name of the blob container used for report CSV exports (matches appsettings.json ReportExport:BlobContainerName).')
param containerName string = 'report-exports'

resource storageAccount 'Microsoft.Storage/storageAccounts@2023-01-01' = {
  name: storageAccountName
  location: location
  sku: {
    // LRS (locally redundant) is the cheapest replication option - fine for a portfolio demo,
    // not something that needs geo-redundancy.
    name: 'Standard_LRS'
  }
  kind: 'StorageV2'
  properties: {
    minimumTlsVersion: 'TLS1_2'
    allowBlobPublicAccess: false
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-01-01' = {
  parent: storageAccount
  name: 'default'
}

resource container 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-01-01' = {
  parent: blobService
  name: containerName
  properties: {
    // Private - nobody can read a report export without a signed (SAS) URL, which is the whole
    // point of this milestone. allowBlobPublicAccess above is the account-wide switch; this is
    // the per-container one.
    publicAccess: 'None'
  }
}

@description('Full connection string, including the account key - the app needs this (not just a URI) until Milestone 5 swaps to Managed Identity + a user-delegation SAS.')
@secure()
output connectionString string = 'DefaultEndpointsProtocol=https;AccountName=${storageAccount.name};AccountKey=${storageAccount.listKeys().keys[0].value};EndpointSuffix=core.windows.net'

output storageAccountName string = storageAccount.name
