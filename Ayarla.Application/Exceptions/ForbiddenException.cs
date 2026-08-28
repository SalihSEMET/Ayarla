namespace Ayarla.Application.Exceptions;

public sealed class ForbiddenException : AyarlaException
{
    public ForbiddenException(string message)
        : base(message)
    {
    }
}
