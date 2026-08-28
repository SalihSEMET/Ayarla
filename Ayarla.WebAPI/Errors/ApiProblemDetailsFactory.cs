using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Errors;

public sealed class ApiProblemDetailsFactory
{
    private const string ProblemTypePrefix = "urn:ayarla:problem:";

    public ProblemDetails Create(
        HttpContext httpContext,
        int statusCode,
        string? errorCode = null,
        string? title = null,
        string? detail = null,
        IReadOnlyDictionary<string, string[]>? errors = null)
    {
        var defaults = GetDefaults(statusCode);
        var resolvedErrorCode = errorCode ?? defaults.ErrorCode;
        ProblemDetails problemDetails = errors is null
            ? new ProblemDetails()
            : new ValidationProblemDetails(errors.ToDictionary(
                pair => pair.Key,
                pair => pair.Value,
                StringComparer.Ordinal));

        problemDetails.Status = statusCode;
        problemDetails.Type = ProblemTypePrefix + resolvedErrorCode;
        problemDetails.Title = title ?? defaults.Title;
        problemDetails.Detail = detail ?? defaults.Detail;
        problemDetails.Instance = GetInstance(httpContext);
        problemDetails.Extensions["errorCode"] = resolvedErrorCode;
        problemDetails.Extensions["traceId"] = CorrelationIdMiddleware.GetCorrelationId(httpContext);

        return problemDetails;
    }

    public void ApplyDefaults(HttpContext httpContext, ProblemDetails problemDetails)
    {
        var statusCode = problemDetails.Status ?? httpContext.Response.StatusCode;
        if (statusCode < StatusCodes.Status400BadRequest)
        {
            statusCode = StatusCodes.Status500InternalServerError;
        }

        var defaults = GetDefaults(statusCode);
        var errorCode = problemDetails.Extensions.TryGetValue("errorCode", out var existingCode) &&
                        existingCode is string existingCodeValue &&
                        !string.IsNullOrWhiteSpace(existingCodeValue)
            ? existingCodeValue
            : defaults.ErrorCode;

        problemDetails.Status = statusCode;
        problemDetails.Type ??= ProblemTypePrefix + errorCode;
        problemDetails.Title ??= defaults.Title;
        problemDetails.Detail ??= defaults.Detail;
        problemDetails.Instance ??= GetInstance(httpContext);
        problemDetails.Extensions["errorCode"] = errorCode;
        problemDetails.Extensions["traceId"] = CorrelationIdMiddleware.GetCorrelationId(httpContext);
    }

    private static string? GetInstance(HttpContext httpContext)
    {
        var path = httpContext.Request.PathBase.Add(httpContext.Request.Path);
        return path.HasValue ? path.Value : null;
    }

    private static ProblemDefaults GetDefaults(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => new(
            ApiErrorCodes.InvalidRequest,
            "Invalid request",
            "The request could not be processed."),
        StatusCodes.Status401Unauthorized => new(
            ApiErrorCodes.AuthenticationRequired,
            "Authentication required",
            "Authentication is required to access this resource."),
        StatusCodes.Status403Forbidden => new(
            ApiErrorCodes.Forbidden,
            "Access forbidden",
            "You do not have permission to access this resource."),
        StatusCodes.Status404NotFound => new(
            ApiErrorCodes.EndpointNotFound,
            "Endpoint not found",
            "The requested endpoint was not found."),
        StatusCodes.Status409Conflict => new(
            ApiErrorCodes.Conflict,
            "Conflict",
            "The request conflicts with the current state of the resource."),
        StatusCodes.Status429TooManyRequests => new(
            ApiErrorCodes.RateLimitExceeded,
            "Too many requests",
            "The request limit has been exceeded. Try again later."),
        StatusCodes.Status503ServiceUnavailable => new(
            ApiErrorCodes.DependencyUnavailable,
            "Service unavailable",
            "A required service is temporarily unavailable."),
        StatusCodes.Status500InternalServerError => new(
            ApiErrorCodes.InternalError,
            "Unexpected error",
            "An unexpected error occurred."),
        _ => new(
            statusCode >= StatusCodes.Status500InternalServerError
                ? ApiErrorCodes.InternalError
                : ApiErrorCodes.InvalidRequest,
            statusCode >= StatusCodes.Status500InternalServerError
                ? "Unexpected error"
                : "Request failed",
            statusCode >= StatusCodes.Status500InternalServerError
                ? "An unexpected error occurred."
                : "The request could not be completed.")
    };

    private sealed record ProblemDefaults(string ErrorCode, string Title, string Detail);
}
