using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ayarla.WebAPI.Errors;

public static class ApiErrorHandlingExtensions
{
    public static IServiceCollection AddAyarlaProblemDetails(
        this IServiceCollection services)
    {
        services.TryAddSingleton<ApiProblemDetailsFactory>();
        services.TryAddSingleton<ApiProblemDetailsWriter>();
        services.AddExceptionHandler<ApiExceptionHandler>();
        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = context =>
            {
                var factory = context.HttpContext.RequestServices
                    .GetRequiredService<ApiProblemDetailsFactory>();
                factory.ApplyDefaults(context.HttpContext, context.ProblemDetails);
            };
        });
        services.Configure<ApiBehaviorOptions>(options =>
        {
            options.SuppressMapClientErrors = true;
            options.InvalidModelStateResponseFactory = actionContext =>
            {
                var errors = actionContext.ModelState
                    .Where(pair => pair.Value is { Errors.Count: > 0 })
                    .ToDictionary(
                        pair => pair.Key,
                        pair => pair.Value!.Errors
                            .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage)
                                ? "The supplied value is invalid."
                                : error.ErrorMessage)
                            .Distinct(StringComparer.Ordinal)
                            .ToArray(),
                        StringComparer.Ordinal);
                var factory = actionContext.HttpContext.RequestServices
                    .GetRequiredService<ApiProblemDetailsFactory>();
                var problemDetails = factory.Create(
                    actionContext.HttpContext,
                    StatusCodes.Status400BadRequest,
                    ApiErrorCodes.ValidationError,
                    "Validation failed",
                    "One or more validation errors occurred.",
                    errors);
                var result = new BadRequestObjectResult(problemDetails);
                result.ContentTypes.Add("application/problem+json");
                return result;
            };
        });

        return services;
    }

    public static IApplicationBuilder UseAyarlaProblemDetails(
        this IApplicationBuilder application)
    {
        application.UseMiddleware<CorrelationIdMiddleware>();
        application.UseExceptionHandler();
        application.UseStatusCodePages(async statusCodeContext =>
        {
            var httpContext = statusCodeContext.HttpContext;
            var writer = httpContext.RequestServices
                .GetRequiredService<ApiProblemDetailsWriter>();
            await writer.WriteForStatusAsync(
                httpContext,
                httpContext.Response.StatusCode,
                httpContext.RequestAborted);
        });

        return application;
    }
}
