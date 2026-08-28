using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Errors;

public sealed class ApiProblemDetailsWriter(
    IProblemDetailsService problemDetailsService,
    ApiProblemDetailsFactory problemDetailsFactory)
{
    private static readonly JsonSerializerOptions FallbackSerializerOptions =
        new(JsonSerializerDefaults.Web);

    public ValueTask WriteForStatusAsync(
        HttpContext httpContext,
        int statusCode,
        CancellationToken cancellationToken = default) =>
        WriteAsync(
            httpContext,
            problemDetailsFactory.Create(httpContext, statusCode),
            cancellationToken);

    public async ValueTask WriteAsync(
        HttpContext httpContext,
        ProblemDetails problemDetails,
        CancellationToken cancellationToken = default)
    {
        problemDetailsFactory.ApplyDefaults(httpContext, problemDetails);
        httpContext.Response.StatusCode =
            problemDetails.Status ?? StatusCodes.Status500InternalServerError;

        var written = await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problemDetails
        });
        if (written)
        {
            return;
        }

        httpContext.Response.ContentType = "application/problem+json; charset=utf-8";
        await JsonSerializer.SerializeAsync(
            httpContext.Response.Body,
            problemDetails,
            problemDetails.GetType(),
            FallbackSerializerOptions,
            cancellationToken);
    }
}
