namespace Ayarla.Application.Exceptions;

public sealed class ConflictException : AyarlaException
{
    public ConflictException(string message)
        : base(message)
    {
    }

    public ConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
