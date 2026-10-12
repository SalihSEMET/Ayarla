namespace Ayarla.WebAPI.Demo;

// Bounded serial preparation. Heavy clone/cleanup is never an HTTP request.
// SQL owns the durable pool and cross-process lock; a restart is recoverable.
public sealed class DemoPoolBackgroundService(DemoWorkspaceCatalog catalog,
    ILogger<DemoPoolBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var prepared = false;
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                deadline.CancelAfter(TimeSpan.FromMinutes(10));
                var started = System.Diagnostics.Stopwatch.StartNew();
                prepared = await catalog.MaintainPoolAsync(deadline.Token);
                if (prepared) logger.LogInformation("Demo pool prepared one workspace in {ElapsedMs} ms.", started.ElapsedMilliseconds);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e)
            {
                // Never log capabilities, account data, connection strings or
                // dynamic SQL. Failed transactions cannot publish a ready slot.
                logger.LogWarning("Demo pool maintenance failed ({ErrorType}); retrying in background.", e.GetType().Name);
            }
            try { await Task.Delay(TimeSpan.FromSeconds(prepared ? 2 : 15), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
