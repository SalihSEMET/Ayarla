targetScope = 'resourceGroup'

@allowed(['swedencentral'])
param location string = 'swedencentral'
param environmentName string
@minLength(3)
@maxLength(32)
param appName string
@description('Reviewed public API image pinned to its immutable digest. No SQL or signing secrets are provided.')
param image string
@minLength(1)
@maxLength(8)
@description('Approved tester IPv4 /32 addresses only. No public application routes exist in this revision.')
param acceptanceClientIPv4Cidrs array

resource environment 'Microsoft.App/managedEnvironments@2025-01-01' existing = {
  name: environmentName
}
var apiHost = '${appName}.${environment.properties.defaultDomain}'
resource api 'Microsoft.App/containerApps@2025-01-01' = {
  name: appName
  location: location
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      maxInactiveRevisions: 1
      ingress: {
        external: true
        targetPort: 8080
        transport: 'auto'
        allowInsecure: false
        ipSecurityRestrictions: [for (cidr, index) in acceptanceClientIPv4Cidrs: {
          name: 'acceptance-${index}'
          action: 'Allow'
          ipAddressRange: cidr
          description: 'Temporary restricted gateway verification'
        }]
      }
    }
    template: {
      containers: [{
        name: 'api'
        image: image
        resources: { cpu: json('0.5'), memory: '1Gi' }
        env: [
          { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
          { name: 'ASPNETCORE_HTTP_PORTS', value: '8080' }
          { name: 'AYARLA_INGRESS_PROBE', value: 'true' }
          { name: 'AllowedHosts', value: apiHost }
          { name: 'DOTNET_EnableDiagnostics', value: '0' }
        ]
        volumeMounts: [{ volumeName: 'key-ring', mountPath: '/var/ayarla/keys' }]
        probes: [{ type: 'Startup', tcpSocket: { port: 8080 }, periodSeconds: 5, timeoutSeconds: 3, failureThreshold: 36 }]
      }]
      volumes: [{
        name: 'key-ring'
        storageType: 'AzureFile'
        storageName: 'ayarla-keys'
        mountOptions: 'dir_mode=0700,file_mode=0600,uid=1654,gid=1654'
      }]
      scale: { minReplicas: 0, maxReplicas: 1 }
    }
  }
}
output apiOrigin string = 'https://${apiHost}'
