namespace Ayarla.Application.Exceptions;

/// <summary>
/// Base type for application failures whose message is safe to return to API clients.
/// </summary>
public abstract class AyarlaException : Exception
{
    protected AyarlaException(string message)
        : base(message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
    }

    protected AyarlaException(string message, Exception innerException)
        : base(message, innerException)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
    }
}
