using Ayarla.Application.Interfaces.Services;
using Microsoft.AspNetCore.DataProtection;

namespace Ayarla.WebAPI.Services;

public sealed class SecuritySecretProtector(IDataProtectionProvider provider) : ISecuritySecretProtector
{
    public string Protect(string purpose, string value) =>
        provider.CreateProtector("Ayarla.IdentityTrust.v1", purpose).Protect(value);
    public string Unprotect(string purpose, string value) =>
        provider.CreateProtector("Ayarla.IdentityTrust.v1", purpose).Unprotect(value);
}
