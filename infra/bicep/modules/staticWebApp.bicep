@description('Name of the Static Web App - hosts the built Angular frontend.')
param name string

@description('Static Web Apps are only available in a handful of regions - this is deliberately a separate parameter from the API\'s region, not reused from the parent template.')
param location string

resource staticWebApp 'Microsoft.Web/staticSites@2022-09-01' = {
  name: name
  location: location
  sku: {
    // Free tier: 100GB bandwidth/month, custom domains, free SSL - plenty for a portfolio demo.
    name: 'Free'
    tier: 'Free'
  }
  properties: {
    // Deployment happens via GitHub Actions (Milestone 4), not Bicep - this resource just needs
    // to exist; the frontend's actual files get pushed by the Azure/static-web-apps-deploy
    // action using a deployment token this resource exposes.
    buildProperties: {
      skipGithubActionWorkflowGeneration: true
    }
  }
}

output defaultHostname string = staticWebApp.properties.defaultHostname
output name string = staticWebApp.name
