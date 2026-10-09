namespace Ayarla.WebAPI.Versioning;

public sealed class ApiCompatibilityMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var kind = ApiVersionPath.Classify(context.Request.Path);
        if (kind != ApiPathKind.NonApi)
        {
            context.Response.OnStarting(() =>
            {
                context.Response.Headers["Ayarla-Supported-Api-Versions"] = "1";
                if (kind is ApiPathKind.Legacy or ApiPathKind.V1)
                    context.Response.Headers["Ayarla-Api-Version"] = "1";
                // No customer identifiers, route/query values or authentication data in this metadata.
                if (kind == ApiPathKind.Legacy)
                    context.Response.Headers["Ayarla-Legacy-Api"] = "true";
                return Task.CompletedTask;
            });
        }
        await next(context);
    }
}
