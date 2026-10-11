using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Services;
using Microsoft.AspNetCore.DataProtection;

namespace Ayarla.WebAPI.Demo;

public sealed class DemoSecuritySecretProtector(IDataProtectionProvider provider, IDemoWorkspace workspace) : ISecuritySecretProtector
{
    private IDataProtector Protector(string purpose) => provider.CreateProtector("Ayarla.Portfolio.v1",
        (workspace.Id ?? throw new InvalidOperationException("Demo workspace required.")).ToString("N"), purpose);
    public string Protect(string purpose, string value) => Protector(purpose).Protect(value);
    public string Unprotect(string purpose, string value) => Protector(purpose).Unprotect(value);
}
