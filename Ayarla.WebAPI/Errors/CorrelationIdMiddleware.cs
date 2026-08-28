using System.Diagnostics;

namespace Ayarla.WebAPI.Errors;

public sealed class CorrelationIdMiddleware(
    RequestDelegate next,
    ILogger<CorrelationIdMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-ID";

    private const int MaximumLength = 128;
    private static readonly object ItemKey = new();

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = TryReadCorrelationId(context.Request, out var suppliedCorrelationId)
            ? suppliedCorrelationId
            : CreateCorrelationId();

        context.Items[ItemKey] = correlationId;
        context.TraceIdentifier = correlationId;
        context.Response.Headers[HeaderName] = correlationId;
        context.Response.OnStarting(
            static state =>
            {
                var (response, value) = ((HttpResponse Response, string Value))state;
                response.Headers[HeaderName] = value;
                return Task.CompletedTask;
            },
            (context.Response, correlationId));

        using (logger.BeginScope(new Dictionary<string, object>
               {
                   ["CorrelationId"] = correlationId
               }))
        {
            await next(context);
        }
    }

    public static string GetCorrelationId(HttpContext context) =>
        context.Items.TryGetValue(ItemKey, out var value) && value is string correlationId
            ? correlationId
            : context.TraceIdentifier;

    private static string CreateCorrelationId()
    {
        var activityTraceId = Activity.Current?.TraceId.ToString();
        return string.IsNullOrWhiteSpace(activityTraceId)
            ? Guid.NewGuid().ToString("N")
            : activityTraceId;
    }

    private static bool TryReadCorrelationId(
        HttpRequest request,
        out string correlationId)
    {
        correlationId = string.Empty;
        if (!request.Headers.TryGetValue(HeaderName, out var values) || values.Count != 1)
        {
            return false;
        }

        var candidate = values[0];
        if (string.IsNullOrWhiteSpace(candidate) ||
            candidate.Length > MaximumLength ||
            candidate.Any(character => !IsAllowedCharacter(character)))
        {
            return false;
        }

        correlationId = candidate;
        return true;
    }

    private static bool IsAllowedCharacter(char character) =>
        character is >= 'a' and <= 'z' or
            >= 'A' and <= 'Z' or
            >= '0' and <= '9' or
            '-' or '_' or '.' or ':';
}
