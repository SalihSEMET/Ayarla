namespace Ayarla.Application.Exceptions;

public sealed class ExternalDependencyException : AyarlaException
{
    public ExternalDependencyException(string message)
        : base(message)
    {
    }

    public ExternalDependencyException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
