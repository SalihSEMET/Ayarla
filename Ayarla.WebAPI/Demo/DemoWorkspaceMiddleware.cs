using Ayarla.Infrastructure.Demo;

namespace Ayarla.WebAPI.Demo;

public sealed class DemoWorkspaceMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, DemoOptions options, DemoWorkspaceCatalog catalog)
    {
        if (!options.Enabled) { await next(http); return; }
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["Referrer-Policy"] = "no-referrer";
        var path = http.Request.Path.Value ?? "";
        var apiPath = path.Replace("/api/v1/", "/api/", StringComparison.OrdinalIgnoreCase);
        if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) ||
            apiPath is "/api/demo/status" or "/api/demo/visits" || http.Request.Method == "OPTIONS")
        { await next(http); return; }
        var header = http.Request.Headers[DemoSchema.Header];
        var lease = header.Count == 1 ? await catalog.FindAsync(header[0], http.RequestAborted) : null;
        if (lease is null)
        {
            http.Response.StatusCode = StatusCodes.Status409Conflict;
            await http.Response.WriteAsJsonAsync(new { errorCode = "demo-visit-required",
                detail = "Demo ziyaretin sona erdi. Yeni bir ziyaret başlat; önceki değişiklikler yeni ziyarete taşınmaz." }, http.RequestAborted);
            return;
        }
        http.Items[DemoWorkspaceContext.ItemKey] = lease;
        await next(http);
    }
}
