namespace Ayarla.Application.Exceptions;

public sealed class ResourceNotFoundException : AyarlaException
{
    public ResourceNotFoundException(string message)
        : base(message)
    {
    }
}
