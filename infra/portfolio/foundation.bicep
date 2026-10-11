targetScope = 'resourceGroup'

// Configuration only. Deploy ONLY with separate approval, to a NEW resource group.
// The student subscription's region policy excludes West Europe. Sweden Central
// was explicitly approved after checking SQL Basic and Container Apps support.
@allowed(['swedencentral'])
param location string = 'swedencentral'
@minLength(3)
@maxLength(40)
param environmentName string
@minLength(3)
@maxLength(50)
param sqlServerName string
@minLength(3)
@maxLength(24)
param storageAccountName string
param sqlAdministratorLogin string
@secure()
@minLength(16)
param sqlAdministratorPassword string

// Single IPv4 addresses only: administrator's approved IP first, then the
// environment's outbound IPs. No 0.0.0.0 "allow all Azure services" rule.
param approvedSqlClientIPv4Addresses array = []

resource sqlServer 'Microsoft.Sql/servers@2023-08-01' = {
  name: sqlServerName
  location: location
  properties: {
    administratorLogin: sqlAdministratorLogin
    administratorLoginPassword: sqlAdministratorPassword
    version: '12.0'
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }
}

resource sqlFirewallRules 'Microsoft.Sql/servers/firewallRules@2023-08-01' = [for (address, index) in approvedSqlClientIPv4Addresses: {
  parent: sqlServer
  name: 'approved-client-${index}'
  properties: { startIpAddress: address, endIpAddress: address }
}]

resource portfolioDatabase 'Microsoft.Sql/servers/databases@2023-08-01' = {
  parent: sqlServer
  name: 'AyarlaPortfolio'
  location: location
  sku: { name: 'Basic', tier: 'Basic', capacity: 5 }
  properties: {
    maxSizeBytes: 2147483648
    zoneRedundant: false
    readScale: 'Disabled'
  }
}

resource storageAccount 'Microsoft.Storage/storageAccounts@2025-01-01' = {
  name: storageAccountName
  location: location
  kind: 'StorageV2'
  sku: { name: 'Standard_LRS' }
  properties: {
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
    allowBlobPublicAccess: false
    allowSharedKeyAccess: true // Required for this Azure Files mount; not an anonymous share.
    publicNetworkAccess: 'Enabled'
    networkAcls: { defaultAction: 'Allow' }
  }
}
resource fileService 'Microsoft.Storage/storageAccounts/fileServices@2025-01-01' = {
  parent: storageAccount
  name: 'default'
  properties: {}
}
resource keyShare 'Microsoft.Storage/storageAccounts/fileServices/shares@2025-01-01' = {
  parent: fileService
  name: 'ayarla-keys'
  properties: { enabledProtocols: 'SMB', shareQuota: 1, accessTier: 'TransactionOptimized' }
}

resource environment 'Microsoft.App/managedEnvironments@2026-07-01' = {
  name: environmentName
  location: location
  properties: {
    // Explicit standard workload-profiles mode: Express cannot mount Azure Files.
    // Only the Consumption profile is requested; no dedicated nodes are created.
    environmentMode: 'WorkloadProfiles'
    // Azure CLI maps --logs-destination none to JSON null, not the string "none".
    // ARM preflight rejects that string; null disables saved logs without a workspace.
    appLogsConfiguration: { destination: null }
    workloadProfiles: [{ name: 'Consumption', workloadProfileType: 'Consumption' }]
  }
}
resource keyStorage 'Microsoft.App/managedEnvironments/storages@2025-01-01' = {
  parent: environment
  name: 'ayarla-keys'
  properties: {
    azureFile: {
      accessMode: 'ReadWrite'
      accountName: storageAccount.name
      accountKey: storageAccount.listKeys().keys[0].value
      shareName: keyShare.name
    }
  }
}

// Only public resource coordinates; never credentials, account keys or BACPACs.
output databaseHost string = sqlServer.properties.fullyQualifiedDomainName
output databaseName string = portfolioDatabase.name
output environmentResourceId string = environment.id
output environmentDefaultDomain string = environment.properties.defaultDomain
output keyStorageName string = keyStorage.name
