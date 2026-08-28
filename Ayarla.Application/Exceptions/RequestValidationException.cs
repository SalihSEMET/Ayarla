namespace Ayarla.Application.Exceptions;

public sealed class RequestValidationException : AyarlaException
{
    public RequestValidationException(
        string message,
        IReadOnlyDictionary<string, string[]>? errors = null)
        : base(message)
    {
        Errors = errors ?? new Dictionary<string, string[]>();
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; }
}
