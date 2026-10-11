using Ayarla.Application.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.WebAPI.Errors;

public sealed class ApiExceptionHandler(
    ILogger<ApiExceptionHandler> logger,
    ApiProblemDetailsFactory problemDetailsFactory,
    ApiProblemDetailsWriter problemDetailsWriter) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException &&
            httpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogDebug(
                "Request {TraceId} was cancelled by the client.",
                CorrelationIdMiddleware.GetCorrelationId(httpContext));
            return false;
        }

        var mapping = MapException(exception);
        LogException(httpContext, exception, mapping.StatusCode);

        var problemDetails = problemDetailsFactory.Create(
            httpContext,
            mapping.StatusCode,
            mapping.ErrorCode,
            mapping.Title,
            mapping.Detail,
            mapping.Errors);
        await problemDetailsWriter.WriteAsync(
            httpContext,
            problemDetails,
            cancellationToken);

        return true;
    }

    private void LogException(
        HttpContext httpContext,
        Exception exception,
        int statusCode)
    {
        var traceId = CorrelationIdMiddleware.GetCorrelationId(httpContext);
        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(
                exception,
                "Unhandled API exception for request {TraceId}.",
                traceId);
            return;
        }

        logger.LogWarning(
            exception,
            "API request {TraceId} failed with status code {StatusCode}.",
            traceId,
            statusCode);
    }

    private static ExceptionMapping MapException(Exception exception) => exception switch
    {
        DbUpdateException { InnerException: Microsoft.Data.SqlClient.SqlException { Number: 51003 } } => new(
            StatusCodes.Status409Conflict, ApiErrorCodes.Conflict, "Demo quota",
            "Demo ziyaretinin veri veya görsel sınırına ulaşıldı. Yeni bir ziyaret başlat."),
        Microsoft.Data.SqlClient.SqlException { Number: 51003 } => new(
            StatusCodes.Status409Conflict, ApiErrorCodes.Conflict, "Demo quota",
            "Demo ziyaretinin veri veya görsel sınırına ulaşıldı. Yeni bir ziyaret başlat."),
        RequestValidationException validationException => new(
            StatusCodes.Status400BadRequest,
            ApiErrorCodes.ValidationError,
            "Validation failed",
            validationException.Message,
            validationException.Errors),
        AuthenticationFailedException authenticationException => new(
            StatusCodes.Status401Unauthorized,
            ApiErrorCodes.AuthenticationFailed,
            "Authentication failed",
            authenticationException.Message),
        ForbiddenException forbiddenException => new(
            StatusCodes.Status403Forbidden,
            ApiErrorCodes.Forbidden,
            "Access forbidden",
            forbiddenException.Message),
        ResourceNotFoundException notFoundException => new(
            StatusCodes.Status404NotFound,
            ApiErrorCodes.ResourceNotFound,
            "Resource not found",
            notFoundException.Message),
        ConflictException conflictException => new(
            StatusCodes.Status409Conflict,
            ApiErrorCodes.Conflict,
            "Conflict",
            conflictException.Message),
        ExternalDependencyException dependencyException => new(
            StatusCodes.Status503ServiceUnavailable,
            ApiErrorCodes.DependencyUnavailable,
            "Service unavailable",
            dependencyException.Message),
        ArgumentException => new(
            StatusCodes.Status400BadRequest,
            ApiErrorCodes.ValidationError,
            "Validation failed",
            "The request contains invalid values."),
        KeyNotFoundException => new(
            StatusCodes.Status404NotFound,
            ApiErrorCodes.ResourceNotFound,
            "Resource not found",
            "The requested resource was not found."),
        DbUpdateConcurrencyException => new(
            StatusCodes.Status409Conflict,
            ApiErrorCodes.ConcurrencyConflict,
            "Concurrency conflict",
            "The resource was changed by another request. Reload it and try again."),
        HttpRequestException => new(
            StatusCodes.Status503ServiceUnavailable,
            ApiErrorCodes.DependencyUnavailable,
            "Service unavailable",
            "A required service is temporarily unavailable."),
        TaskCanceledException => new(
            StatusCodes.Status503ServiceUnavailable,
            ApiErrorCodes.DependencyUnavailable,
            "Service unavailable",
            "A required service did not respond in time."),
        _ => new(
            StatusCodes.Status500InternalServerError,
            ApiErrorCodes.InternalError,
            "Unexpected error",
            "An unexpected error occurred.")
    };

    private sealed record ExceptionMapping(
        int StatusCode,
        string ErrorCode,
        string Title,
        string Detail,
        IReadOnlyDictionary<string, string[]>? Errors = null);
}
