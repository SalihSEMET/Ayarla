namespace Ayarla.Application.Exceptions;

public sealed class AuthenticationFailedException : AyarlaException
{
    public AuthenticationFailedException(string message)
        : base(message)
    {
    }

    public AuthenticationFailedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
