using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace Ayarla.Architecture.Tests;

// Opt-in only: real loopback HTTP/WebSockets, synthetic GUID database, no workers/SMTP/push.
// Normal CI stays fast and never opens this listener or performs a timed load experiment.
public sealed partial class OwnerDataHttpIntegrationTests
{
    private readonly ITestOutputHelper _output;
    public OwnerDataHttpIntegrationTests(ITestOutputHelper output) => _output = output;

    [RuntimeAcceptanceFact]
    public async Task Loopback_pages_websocket_reconnect_and_single_instance_load()
    {
        await SeedAcceptanceDataAsync();
        var auth = await LoginAsync("first-owner", _first.Id);
        SetToken(auth.AccessToken);
        Assert.Equal("http://localhost:5185/", _client.BaseAddress!.AbsoluteUri);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/v2/business/profile")).StatusCode);
        foreach (var path in new[] { "/api/business/profile", "/api/v1/business/profile" })
            Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync(path)).StatusCode);

        var seen = new HashSet<Guid>();
        string? cursor = null;
        do
        {
            var page = await _client.GetFromJsonAsync<JsonElement>("/api/v1/dashboard/appointments/page?pageSize=30" +
                (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)));
            var items = page.GetProperty("items");
            Assert.InRange(items.GetArrayLength(), 1, 30);
            foreach (var item in items.EnumerateArray()) Assert.True(seen.Add(item.GetProperty("id").GetGuid()));
            cursor = page.GetProperty("nextCursor").GetString();
        } while (cursor is not null);
        Assert.Equal(102, seen.Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/api/v1/discovery/businesses?pageSize=20&openNow=true")).StatusCode);
        using var discoveryResponse = await _client.GetAsync("/api/v1/discovery/businesses?pageSize=20&openNow=true&city=Synthetic");
        Assert.True(discoveryResponse.IsSuccessStatusCode, await discoveryResponse.Content.ReadAsStringAsync());
        var discovery = await discoveryResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1001, discovery.GetProperty("totalCount").GetInt32());
        Assert.Equal(20, discovery.GetProperty("items").GetArrayLength());

        var sockets = new List<ClientWebSocket>();
        try
        {
            foreach (var concurrency in new[] { 1, 10, 50 })
            {
                foreach (var previous in sockets) { previous.Abort(); previous.Dispose(); }
                sockets.Clear();
                auth = await LoginAsync("first-owner", _first.Id);
                SetToken(auth.AccessToken);
                while (sockets.Count < concurrency) sockets.Add(await ConnectQrAsync(auth.AccessToken));
                // Re-negotiate a closed connection; no stale connection/token is reused.
                sockets[0].Abort();
                sockets[0].Dispose();
                sockets[0] = await ConnectQrAsync(auth.AccessToken);
                using var pingStop = new CancellationTokenSource();
                var pings = PingSocketsAsync(sockets, pingStop.Token);
                try { await MeasureReadsAsync(concurrency, TimeSpan.FromSeconds(100)); }
                finally
                {
                    await pingStop.CancelAsync();
                    try { await pings; } catch (OperationCanceledException) when (pingStop.IsCancellationRequested) { }
                }
            }
        }
        finally
        {
            foreach (var socket in sockets) { socket.Abort(); socket.Dispose(); }
        }

        // Optional browser window, bounded to 20 minutes and tied to a repo-local stop marker.
        // The caller deletes no user data; async fixture disposal removes only its own GUID DB.
        var holdText = Environment.GetEnvironmentVariable("AYARLA_ACCEPTANCE_BROWSER_HOLD_SECONDS");
        if (int.TryParse(holdText, out var hold) && hold is > 0 and <= 1200)
        {
            var marker = Path.GetFullPath(Environment.GetEnvironmentVariable("AYARLA_ACCEPTANCE_STOP_FILE")
                ?? throw new InvalidOperationException("A repo-local stop marker is required."));
            var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../artifacts/"));
            if (!marker.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Unsafe stop marker.");
            var deadline = DateTimeOffset.UtcNow.AddSeconds(hold);
            _output.WriteLine("Browser fixture is listening on localhost:5185; external delivery and workers are disabled.");
            while (DateTimeOffset.UtcNow < deadline && !File.Exists(marker)) await Task.Delay(500);
        }
    }

    private async Task SeedAcceptanceDataAsync()
    {
        await using var db = CreateContext();
        var firstBusiness = await db.Businesses.IgnoreQueryFilters().SingleAsync(x => x.TenantId == _first.Id);
        firstBusiness.VerificationStatus = BusinessVerificationStatus.Verified;
        firstBusiness.Category = "Berber";
        firstBusiness.CategoryId = "barber";
        foreach (var day in Enum.GetValues<DayOfWeek>()) db.Add(BusinessOpeningHour.CreateOpen24Hours(firstBusiness.Id, day));
        for (var i = 0; i < 1000; i++)
        {
            var tenant = Tenant.Create($"Synthetic salon {i:D4}", $"acceptance-{i}-{Guid.NewGuid():N}");
            var business = NewBusiness(tenant, _owner);
            business.Category = "Berber";
            business.CategoryId = "barber";
            business.VerificationStatus = BusinessVerificationStatus.Verified;
            db.AddRange(tenant, business);
            foreach (var day in Enum.GetValues<DayOfWeek>()) db.Add(BusinessOpeningHour.CreateOpen24Hours(business.Id, day));
        }
        var source = await db.Appointments.IgnoreQueryFilters().SingleAsync(x => x.TenantId == _first.Id);
        for (var i = 0; i < 101; i++)
        {
            var start = source.StartAtUtc.AddDays(1).AddHours(i);
            db.Add(Appointment.Create(_first.Id, source.CustomerId, source.EmployeeId, source.EmployeeServiceId,
                start, start.AddMinutes(30), start.AddMinutes(30), 900m, null, start.AddDays(-1), start.AddHours(-1)));
        }
        await db.SaveChangesAsync();
        _output.WriteLine("Fixture: 1002 businesses, 103 appointments; owner-visible 102; public/open 1001.");
    }

    private async Task<ClientWebSocket> ConnectQrAsync(string accessToken)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var response = await _client.PostAsync("/hubs/attendance-qr/negotiate?negotiateVersion=1", null, deadline.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var negotiation = await response.Content.ReadFromJsonAsync<JsonElement>(deadline.Token);
        var socket = new ClientWebSocket();
        try
        {
            socket.Options.SetRequestHeader("Authorization", "Bearer " + accessToken);
            var token = negotiation.GetProperty("connectionToken").GetString()!;
            await socket.ConnectAsync(new Uri("ws://localhost:5185/hubs/attendance-qr?id=" + Uri.EscapeDataString(token)), deadline.Token);
            await socket.SendAsync(Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e"),
                WebSocketMessageType.Text, true, deadline.Token);
            var buffer = new byte[4096];
            var frames = new StringBuilder();
            while (!frames.ToString().Contains("QrCodeRefreshed", StringComparison.Ordinal))
            {
                var frame = await socket.ReceiveAsync(buffer, deadline.Token);
                Assert.NotEqual(WebSocketMessageType.Close, frame.MessageType);
                frames.Append(Encoding.UTF8.GetString(buffer, 0, frame.Count));
                Assert.True(frames.Length < 16384, "Expected a bounded QR welcome event.");
            }
            return socket;
        }
        catch { socket.Abort(); socket.Dispose(); throw; }
    }

    private async Task MeasureReadsAsync(int concurrency, TimeSpan duration)
    {
        var latencies = new ConcurrentBag<double>();
        var errors = new ConcurrentBag<int>();
        var paths = new[] { "/api/v1/dashboard/appointments/page?pageSize=30", "/api/business/profile", "/api/employee" };
        var wall = Stopwatch.StartNew();
        await Task.WhenAll(Enumerable.Range(0, concurrency).Select(async worker =>
        {
            var request = worker;
            while (wall.Elapsed < duration)
            {
                var timer = Stopwatch.StartNew();
                try
                {
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                    using var response = await _client.GetAsync(paths[request++ % paths.Length], deadline.Token);
                    _ = await response.Content.ReadAsByteArrayAsync(deadline.Token);
                    if (!response.IsSuccessStatusCode) errors.Add((int)response.StatusCode);
                }
                catch (HttpRequestException) { errors.Add(0); }
                catch (OperationCanceledException) { errors.Add(0); }
                finally { latencies.Add(timer.Elapsed.TotalMilliseconds); }
                await Task.Delay(250); // Bounded synthetic load; not an unthrottled stress attack.
            }
        }));
        var samples = latencies.Order().ToArray();
        double Percentile(double fraction) => samples[(int)Math.Ceiling(fraction * samples.Length) - 1];
        _output.WriteLine($"HTTP clients={concurrency}; requests={samples.Length}; seconds={wall.Elapsed.TotalSeconds:F1}; " +
            $"p50={Percentile(.50):F1}ms; p95={Percentile(.95):F1}ms; p99={Percentile(.99):F1}ms; errors={errors.Count}; " +
            $"managed_memory={GC.GetTotalMemory(false)}; working_set={Environment.WorkingSet}");
        Assert.NotEmpty(samples);
        Assert.Empty(errors);
        // Latency is a recorded local baseline, not a flaky universal hardware assertion/SLA.
    }

    private static async Task PingSocketsAsync(IEnumerable<ClientWebSocket> sockets, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        while (await timer.WaitForNextTickAsync(cancellationToken))
            foreach (var socket in sockets)
                await socket.SendAsync(Encoding.UTF8.GetBytes("{\"type\":6}\u001e"), WebSocketMessageType.Text, true, cancellationToken);
    }
}

public sealed class RuntimeAcceptanceFactAttribute : FactAttribute
{
    public RuntimeAcceptanceFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("AYARLA_ACCEPTANCE_RUNTIME") != "1" ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AYARLA_TEST_SQLSERVER")))
            Skip = "Explicit AYARLA_ACCEPTANCE_RUNTIME=1 and isolated SQL are required for timed loopback acceptance.";
    }
}
