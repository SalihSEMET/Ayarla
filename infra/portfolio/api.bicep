targetScope = 'resourceGroup'

@allowed(['swedencentral'])
param location string = 'swedencentral'
param environmentName string
@minLength(3)
@maxLength(32)
param appName string
@description('Public GHCR image pinned to @sha256:<digest>. Never use a mutable latest tag.')
param image string
@description('Exact HTTPS frontend origin, no trailing slash. Build-time API URL is set separately on Vercel.')
param clientOrigin string
@minLength(1)
@maxLength(8)
@description('Verified immediate ACA ingress proxy CIDRs, not user-supplied X-Forwarded-For values. No trust-all default.')
param trustedProxyNetworks array
@minLength(1)
@description('Approved tester IPv4 /32 CIDRs. Ingress is restricted until public release receives separate approval.')
param acceptanceClientIPv4Cidrs array
param publishPublic bool = false

@secure()
@description('Least-privilege demo runtime principal, NOT SQL administrator. Database=AyarlaPortfolio; Encrypt=True; TrustServerCertificate=False; Max Pool Size=20.')
param runtimeSqlConnection string
@secure()
@minLength(32)
param jwtSigningKey string
@secure()
@minLength(32)
param qrSigningKey string
@secure()
param dataProtectionPfxBase64 string
@secure()
param dataProtectionPfxPassword string

resource environment 'Microsoft.App/managedEnvironments@2025-01-01' existing = {
  name: environmentName
}
resource keyStorage 'Microsoft.App/managedEnvironments/storages@2025-01-01' existing = {
  parent: environment
  name: 'ayarla-keys'
}
var apiHost = '${appName}.${environment.properties.defaultDomain}'
var proxyEnvironment = [for (cidr, index) in trustedProxyNetworks: {
  name: 'PortfolioHosting__TrustedProxyNetworks__${index}'
  value: cidr
}]
var acceptanceRules = [for (cidr, index) in acceptanceClientIPv4Cidrs: {
  name: 'acceptance-${index}'
  action: 'Allow'
  ipAddressRange: cidr
  description: 'Temporary restricted acceptance access'
}]

resource api 'Microsoft.App/containerApps@2025-01-01' = {
  name: appName
  location: location
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      maxInactiveRevisions: 1
      secrets: [
        { name: 'runtime-sql', value: runtimeSqlConnection }
        { name: 'jwt-key', value: jwtSigningKey }
        { name: 'qr-key', value: qrSigningKey }
        { name: 'dp-pfx', value: dataProtectionPfxBase64 }
        { name: 'dp-password', value: dataProtectionPfxPassword }
      ]
      ingress: {
        external: true
        targetPort: 8080
        transport: 'auto' // HTTPS gateway + HTTP container, supports SignalR WebSockets.
        allowInsecure: false
        ipSecurityRestrictions: publishPublic ? [] : acceptanceRules
      }
    }
    template: {
      containers: [
        {
          name: 'api'
          image: image
          resources: { cpu: json('0.5'), memory: '1Gi' }
          env: concat([
            { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
            { name: 'ASPNETCORE_HTTP_PORTS', value: '8080' }
            { name: 'DOTNET_EnableDiagnostics', value: '0' }
            { name: 'AllowedHosts', value: apiHost }
            { name: 'ConnectionStrings__DefaultConnection', secretRef: 'runtime-sql' }
            { name: 'JwtSettings__SecretKey', secretRef: 'jwt-key' }
            { name: 'AttendanceQr__SigningKey', secretRef: 'qr-key' }
            { name: 'PortfolioDemo__Enabled', value: 'true' }
            { name: 'PortfolioHosting__Enabled', value: 'true' }
            { name: 'PortfolioHosting__ClientOrigin', value: clientOrigin }
            { name: 'PortfolioHosting__CertificateBase64', secretRef: 'dp-pfx' }
            { name: 'PortfolioHosting__CertificatePassword', secretRef: 'dp-password' }
            { name: 'Cors__AllowedOrigins__0', value: clientOrigin }
            { name: 'AccountEmail__ClientBaseUrl', value: clientOrigin }
            { name: 'AccountEmail__Provider', value: 'DevelopmentSink' }
            { name: 'AccountEmail__DeliveryEnabled', value: 'false' }
          ], proxyEnvironment)
          volumeMounts: [{ volumeName: 'key-ring', mountPath: '/var/ayarla/keys' }]
          probes: [
            {
              type: 'Startup'
              tcpSocket: { port: 8080 }
              periodSeconds: 5
              timeoutSeconds: 3
              failureThreshold: 36
            }
            {
              type: 'Liveness'
              httpGet: { path: '/health/live', port: 8080, httpHeaders: [{ name: 'Host', value: apiHost }] }
              initialDelaySeconds: 10
              periodSeconds: 30
              timeoutSeconds: 5
              failureThreshold: 3
            }
            {
              type: 'Readiness'
              httpGet: { path: '/health/ready', port: 8080, httpHeaders: [{ name: 'Host', value: apiHost }] }
              initialDelaySeconds: 5
              periodSeconds: 30
              timeoutSeconds: 5
              failureThreshold: 3
            }
          ]
        }
      ]
      volumes: [{
        name: 'key-ring'
        storageType: 'AzureFile'
        storageName: keyStorage.name
        mountOptions: 'dir_mode=0700,file_mode=0600,uid=1654,gid=1654'
      }]
      scale: {
        minReplicas: 1
        maxReplicas: 1
        rules: [{ name: 'http', http: { metadata: { concurrentRequests: '10' } } }]
      }
    }
  }
}

output apiOrigin string = 'https://${apiHost}'
