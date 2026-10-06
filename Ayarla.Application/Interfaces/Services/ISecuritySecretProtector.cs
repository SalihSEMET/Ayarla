namespace Ayarla.Application.Interfaces.Services;

public interface ISecuritySecretProtector
{
    string Protect(string purpose, string value);
    string Unprotect(string purpose, string value);
}
