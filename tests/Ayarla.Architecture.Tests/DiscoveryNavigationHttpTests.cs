using System.Net;
using System.Net.Http.Json;
using Ayarla.Application.DTOs.Business;
using Ayarla.Application.DTOs.Common;
using Ayarla.Application.DTOs.Discovery;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Architecture.Tests;

public sealed partial class OwnerDataHttpIntegrationTests
{
    [SqlHttpFact]
    public async Task Discovery_distinguishes_opening_hours_from_publication_and_filters_published_pages()
    {
        await using (var db = CreateContext())
        {
            db.Add(UserRoleAssignment.Create(_owner.Id, UserRole.Customer));
            await db.SaveChangesAsync();
        }
        var auth = await LoginAsync("first-owner", _first.Id);
        Assert.Contains(UserRole.Customer.ToString(), auth.Roles);
        SetToken(auth.AccessToken);
        var update = await _client.PutAsJsonAsync("/api/business/opening-hours", new UpdateBusinessOpeningHoursDto
        {
            Days = Enum.GetValues<DayOfWeek>().Select(day => new BusinessOpeningHourInputDto
            { DayOfWeek = day, IsOpen24Hours = true, IsClosed = false }).ToList()
        });
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);
        var businessStatus = await _client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/trust-center/business");
        Assert.Equal("PendingVerification", businessStatus.GetProperty("status").GetString());
        // Same user moves from owner access into customer access, as in the reported case.
        // Client role switching keeps the same authenticated token; discovery is public.
        SetToken(auth.AccessToken);
        var pending = await Search("?city=Synthetic&openNow=true");
        Assert.Equal(0, pending.TotalCount);

        await using (var db = CreateContext())
        {
            // Publication is synthetic fixture setup, not a bypass of real approval endpoints.
            var business = await db.Businesses.SingleAsync(x => x.TenantId == _first.Id);
            business.VerificationStatus = BusinessVerificationStatus.Verified;
            business.CategoryId = "hair";
            business.AverageRating = 4.5;
            for (var i = 1; i <= 12; i++)
            {
                var tenant = Tenant.Create($"Synthetic Salon {i:00}", $"discovery-{Guid.NewGuid():N}");
                var extra = NewBusiness(tenant, _owner);
                extra.Name = $"Synthetic Salon {i:00}";
                extra.VerificationStatus = BusinessVerificationStatus.Verified;
                extra.CategoryId = "hair";
                extra.AverageRating = 3;
                db.AddRange(tenant, extra);
            }
            await db.SaveChangesAsync();
        }
        var all = await Search("?city=Synthetic&sort=4&pageSize=12");
        Assert.Equal(13, all.TotalCount);
        Assert.Equal(2, all.TotalPages);
        Assert.Equal(12, all.Items.Count);
        var second = await Search("?city=Synthetic&sort=4&pageSize=12&page=2");
        Assert.Single(second.Items);
        Assert.DoesNotContain(second.Items[0].BusinessId, all.Items.Select(x => x.BusinessId));
        var open = await Search("?city=Synthetic&openNow=true");
        Assert.True(Assert.Single(open.Items).IsOpenNow);
        var filtered = await Search("?search=First&city=Synthetic&district=Synthetic&categoryId=hair&minimumRating=4&openNow=true");
        Assert.Equal("First test business", Assert.Single(filtered.Items).BusinessName);
        Assert.Empty((await Search("?search=NoMatchingBusiness")).Items);
        Assert.Empty((await Search("?minimumRating=5")).Items);
        Assert.Empty((await Search("?categoryId=spa")).Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/api/discovery/businesses?openNow=true")).StatusCode);

        if (Environment.GetEnvironmentVariable("AYARLA_ACCEPTANCE_RUNTIME") == "1" &&
            int.TryParse(Environment.GetEnvironmentVariable("AYARLA_ACCEPTANCE_BROWSER_HOLD_SECONDS"), out var seconds) && seconds is > 0 and <= 1200)
        {
            var stopFile = Environment.GetEnvironmentVariable("AYARLA_ACCEPTANCE_STOP_FILE");
            var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../artifacts/"));
            if (stopFile is null || !Path.GetFullPath(stopFile).StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Browser stop marker must be inside repository artifacts.");
            _output.WriteLine("Synthetic discovery API ready on localhost:5185; delivery and workers disabled.");
            var until = DateTimeOffset.UtcNow.AddSeconds(seconds);
            while (DateTimeOffset.UtcNow < until && !File.Exists(stopFile)) await Task.Delay(500);
        }
    }

    private async Task<PagedResultDto<PublicBusinessDto>> Search(string query) =>
        (await _client.GetFromJsonAsync<PagedResultDto<PublicBusinessDto>>("/api/discovery/businesses" + query))!;
}
