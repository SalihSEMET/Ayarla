using System.Text.Json;
using Ayarla.Application.Exceptions;
using Ayarla.WebAPI.Errors;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Ayarla.Architecture.Tests;

public sealed class ApiProblemDetailsTests
{
    [Fact]
    public async Task Unknown_exception_returns_safe_problem_details_contract()
    {
        const string sensitiveMessage = "sensitive database detail";

        var response = await ExecuteExceptionAsync(new Exception(sensitiveMessage));
        using var document = JsonDocument.Parse(response.Body);
        var root = document.RootElement;

        Assert.Equal(StatusCodes.Status500InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.ContentType);
        Assert.Equal(ApiErrorCodes.InternalError, root.GetProperty("errorCode").GetString());
        Assert.Equal("An unexpected error occurred.", root.GetProperty("detail").GetString());
        Assert.DoesNotContain(sensitiveMessage, response.Body, StringComparison.Ordinal);
        Assert.Equal(response.CorrelationId, root.GetProperty("traceId").GetString());
        Assert.False(string.IsNullOrWhiteSpace(response.CorrelationId));
    }

    [Theory]
    [InlineData("argument", StatusCodes.Status400BadRequest, ApiErrorCodes.ValidationError)]
    [InlineData("missing", StatusCodes.Status404NotFound, ApiErrorCodes.ResourceNotFound)]
    [InlineData("concurrency", StatusCodes.Status409Conflict, ApiErrorCodes.ConcurrencyConflict)]
    [InlineData("dependency", StatusCodes.Status503ServiceUnavailable, ApiErrorCodes.DependencyUnavailable)]
    public async Task Built_in_exceptions_use_safe_generic_mappings(
        string exceptionKind,
        int expectedStatus,
        string expectedErrorCode)
    {
        const string sensitiveMessage = "internal implementation detail";
        Exception exception = exceptionKind switch
        {
            "argument" => new ArgumentException(sensitiveMessage),
            "missing" => new KeyNotFoundException(sensitiveMessage),
            "concurrency" => new DbUpdateConcurrencyException(sensitiveMessage),
            "dependency" => new HttpRequestException(sensitiveMessage),
            _ => throw new InvalidOperationException("Unknown test exception kind.")
        };

        var response = await ExecuteExceptionAsync(exception);
        using var document = JsonDocument.Parse(response.Body);

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal(
            expectedErrorCode,
            document.RootElement.GetProperty("errorCode").GetString());
        Assert.DoesNotContain(sensitiveMessage, response.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("invalid-operation")]
    [InlineData("unauthorized-access")]
    public async Task Ambiguous_exceptions_are_not_blanket_mapped(string exceptionKind)
    {
        const string sensitiveMessage = "ambiguous internal failure";
        Exception exception = exceptionKind == "invalid-operation"
            ? new InvalidOperationException(sensitiveMessage)
            : new UnauthorizedAccessException(sensitiveMessage);

        var response = await ExecuteExceptionAsync(exception);
        using var document = JsonDocument.Parse(response.Body);

        Assert.Equal(StatusCodes.Status500InternalServerError, response.StatusCode);
        Assert.Equal(
            ApiErrorCodes.InternalError,
            document.RootElement.GetProperty("errorCode").GetString());
        Assert.DoesNotContain(sensitiveMessage, response.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("validation", StatusCodes.Status400BadRequest, ApiErrorCodes.ValidationError)]
    [InlineData("authentication", StatusCodes.Status401Unauthorized, ApiErrorCodes.AuthenticationFailed)]
    [InlineData("forbidden", StatusCodes.Status403Forbidden, ApiErrorCodes.Forbidden)]
    [InlineData("not-found", StatusCodes.Status404NotFound, ApiErrorCodes.ResourceNotFound)]
    [InlineData("conflict", StatusCodes.Status409Conflict, ApiErrorCodes.Conflict)]
    [InlineData("dependency", StatusCodes.Status503ServiceUnavailable, ApiErrorCodes.DependencyUnavailable)]
    public async Task Typed_application_exceptions_preserve_safe_details(
        string exceptionKind,
        int expectedStatus,
        string expectedErrorCode)
    {
        const string safeDetail = "A safe explanation for the client.";
        Exception exception = exceptionKind switch
        {
            "validation" => new RequestValidationException(safeDetail),
            "authentication" => new AuthenticationFailedException(safeDetail),
            "forbidden" => new ForbiddenException(safeDetail),
            "not-found" => new ResourceNotFoundException(safeDetail),
            "conflict" => new ConflictException(safeDetail),
            "dependency" => new ExternalDependencyException(safeDetail),
            _ => throw new InvalidOperationException("Unknown test exception kind.")
        };

        var response = await ExecuteExceptionAsync(exception);
        using var document = JsonDocument.Parse(response.Body);

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal(
            expectedErrorCode,
            document.RootElement.GetProperty("errorCode").GetString());
        Assert.Equal(safeDetail, document.RootElement.GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData(StatusCodes.Status401Unauthorized, ApiErrorCodes.AuthenticationRequired)]
    [InlineData(StatusCodes.Status403Forbidden, ApiErrorCodes.Forbidden)]
    [InlineData(StatusCodes.Status404NotFound, ApiErrorCodes.EndpointNotFound)]
    [InlineData(StatusCodes.Status429TooManyRequests, ApiErrorCodes.RateLimitExceeded)]
    public void Empty_status_responses_share_the_stable_contract(
        int statusCode,
        string expectedErrorCode)
    {
        var httpContext = new DefaultHttpContext
        {
            TraceIdentifier = "status-test-trace"
        };
        httpContext.Request.Path = "/missing";
        var factory = new ApiProblemDetailsFactory();

        var problemDetails = factory.Create(httpContext, statusCode);

        Assert.Equal(statusCode, problemDetails.Status);
        Assert.Equal(
            expectedErrorCode,
            problemDetails.Extensions["errorCode"] as string);
        Assert.Equal(
            "status-test-trace",
            problemDetails.Extensions["traceId"] as string);
        Assert.Equal($"urn:ayarla:problem:{expectedErrorCode}", problemDetails.Type);
    }

    [Fact]
    public async Task Valid_client_correlation_id_is_echoed_and_used_as_trace_id()
    {
        const string correlationId = "mobile-request-42";

        var response = await ExecuteExceptionAsync(
            new ResourceNotFoundException("The resource was not found."),
            correlationId);
        using var document = JsonDocument.Parse(response.Body);

        Assert.Equal(correlationId, response.CorrelationId);
        Assert.Equal(correlationId, document.RootElement.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task Invalid_client_correlation_id_is_not_reflected()
    {
        const string invalidCorrelationId = "invalid correlation id";

        var response = await ExecuteExceptionAsync(
            new ResourceNotFoundException("The resource was not found."),
            invalidCorrelationId);
        using var document = JsonDocument.Parse(response.Body);

        Assert.NotEqual(invalidCorrelationId, response.CorrelationId);
        Assert.DoesNotContain(" ", response.CorrelationId, StringComparison.Ordinal);
        Assert.Equal(response.CorrelationId, document.RootElement.GetProperty("traceId").GetString());
    }

    [Fact]
    public void Model_validation_uses_problem_details_with_field_errors()
    {
        using var services = CreateServices();
        var httpContext = new DefaultHttpContext
        {
            RequestServices = services,
            TraceIdentifier = "validation-test-trace"
        };
        httpContext.Request.Path = "/api/auth/register";
        var modelState = new ModelStateDictionary();
        modelState.AddModelError("Email", "Email is required.");
        var actionContext = new ActionContext(
            httpContext,
            new RouteData(),
            new ActionDescriptor(),
            modelState);
        var options = services.GetRequiredService<IOptions<ApiBehaviorOptions>>().Value;

        var result = Assert.IsType<BadRequestObjectResult>(
            options.InvalidModelStateResponseFactory(actionContext));
        var problemDetails = Assert.IsType<ValidationProblemDetails>(result.Value);

        Assert.True(options.SuppressMapClientErrors);
        Assert.Contains("application/problem+json", result.ContentTypes);
        Assert.Equal(ApiErrorCodes.ValidationError, problemDetails.Extensions["errorCode"]);
        Assert.Equal("validation-test-trace", problemDetails.Extensions["traceId"]);
        Assert.Equal(["Email is required."], problemDetails.Errors["Email"]);
    }

    private static ServiceProvider CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAyarlaProblemDetails();
        return services.BuildServiceProvider();
    }

    private static async Task<CapturedResponse> ExecuteExceptionAsync(
        Exception exception,
        string? correlationId = null)
    {
        await using var services = CreateServices();
        var httpContext = new DefaultHttpContext
        {
            RequestServices = services
        };
        httpContext.Request.Path = "/api/test";
        httpContext.Response.Body = new MemoryStream();
        if (correlationId is not null)
        {
            httpContext.Request.Headers[CorrelationIdMiddleware.HeaderName] = correlationId;
        }

        var exceptionHandler = Assert.Single(services.GetServices<IExceptionHandler>());
        var middleware = new CorrelationIdMiddleware(
            async context =>
            {
                var handled = await exceptionHandler.TryHandleAsync(
                    context,
                    exception,
                    CancellationToken.None);
                Assert.True(handled);
            },
            NullLogger<CorrelationIdMiddleware>.Instance);

        await middleware.InvokeAsync(httpContext);
        await httpContext.Response.StartAsync();
        httpContext.Response.Body.Position = 0;
        using var reader = new StreamReader(httpContext.Response.Body);
        var body = await reader.ReadToEndAsync();
        var responseCorrelationId = Assert.Single(
            httpContext.Response.Headers[CorrelationIdMiddleware.HeaderName]);
        Assert.False(string.IsNullOrWhiteSpace(responseCorrelationId));

        return new CapturedResponse(
            httpContext.Response.StatusCode,
            httpContext.Response.ContentType?.Split(';', 2)[0] ?? string.Empty,
            responseCorrelationId!,
            body);
    }

    private sealed record CapturedResponse(
        int StatusCode,
        string ContentType,
        string CorrelationId,
        string Body);
}
