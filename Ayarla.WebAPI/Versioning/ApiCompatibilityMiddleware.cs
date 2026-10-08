namespace Ayarla.WebAPI.Versioning;

public sealed class ApiCompatibilityMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.OnStarting(() =>
            {
                context.Response.Headers["Ayarla-Api-Version"] = "1";
                context.Response.Headers["Ayarla-Supported-Api-Versions"] = "1";
                // No customer identifiers, route/query values or authentication data in this metadata.
                if (!context.Request.Path.StartsWithSegments("/api/v1"))
                    context.Response.Headers["Ayarla-Legacy-Api"] = "true";
                return Task.CompletedTask;
            });
        }
        await next(context);
    }
}
