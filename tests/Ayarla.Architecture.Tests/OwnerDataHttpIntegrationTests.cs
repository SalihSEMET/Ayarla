using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.Interfaces;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Authentication;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;

namespace Ayarla.Architecture.Tests;

// These tests use the real login, JWT events, authorization, controllers and SQL filters.
// No mocked tenant/authentication handler: that would hide the construction-order bug.
public sealed partial class OwnerDataHttpIntegrationTests : IAsyncLifetime
{
    private const string DatabasePrefix = "Ayarla_OwnerHttp_";
    private const string Password = "Synthetic-test-password!234";
    private readonly string _connectionString = new SqlConnectionStringBuilder(
        Environment.GetEnvironmentVariable("AYARLA_TEST_SQLSERVER") ?? "")
    {
        InitialCatalog = DatabasePrefix + Guid.NewGuid().ToString("N")
    }.ConnectionString;
    private TestApiFactory? _factory;
    private HttpClient _client = null!;
    private Tenant _first = null!;
    private Tenant _second = null!;
    private AppUser _owner = null!;
    private Employee _otherEmployee = null!;

    public async Task InitializeAsync()
    {
        try
        {
            await InitializeDatabaseAndHostAsync();
        }
        catch
        {
            // xUnit does not call async disposal when fixture initialization fails.
            await DisposeAsync();
            throw;
        }
    }

    private async Task InitializeDatabaseAndHostAsync()
    {
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        _first = Tenant.Create("First test business", "first-test");
        _second = Tenant.Create("Second test business", "second-test");
        _owner = NewUser("first-owner");
        var otherOwner = NewUser("second-owner");
        var firstStaff = NewUser("first-staff");
        var otherStaff = NewUser("second-staff");
        var firstEmployee = Employee.Create(_first.Id, firstStaff.Id, "First specialist");
        var customer = NewUser("customer");
        _otherEmployee = Employee.Create(_second.Id, otherStaff.Id, "Second specialist");
        db.AddRange(_first, _second, _owner, otherOwner, firstStaff, otherStaff,
            customer,
            UserRoleAssignment.Create(_owner.Id, UserRole.BusinessOwner, _first.Id),
            UserRoleAssignment.Create(otherOwner.Id, UserRole.BusinessOwner, _second.Id),
            UserRoleAssignment.Create(firstStaff.Id, UserRole.Employee, _first.Id),
            UserRoleAssignment.Create(otherStaff.Id, UserRole.Employee, _second.Id),
            firstEmployee, _otherEmployee,
            NewBusiness(_first, _owner), NewBusiness(_second, otherOwner));
        db.Add(UserRoleAssignment.Create(customer.Id, UserRole.Customer));
        foreach (var (employee, price) in new[] { (firstEmployee, 900m), (_otherEmployee, 2200m) })
        {
            var service = EmployeeService.CreateApproved(employee.TenantId, employee.Id, "HTTP test service", 30, 0, price);
            var start = new DateTime(2026, 9, 25, 8, 0, 0, DateTimeKind.Utc);
            var appointment = Appointment.Create(employee.TenantId, customer.Id, employee.Id, service.Id,
                start, start.AddMinutes(30), start.AddMinutes(30), price, null, start.AddDays(-1), start.AddHours(-1));
            appointment.TransitionTo(AppointmentLifecycleAction.Approve, AppointmentActorType.BusinessOwner,
                employee.TenantId == _first.Id ? _owner.Id : otherOwner.Id,
                AppointmentStatusReason.Approved, null, start.AddHours(-2));
            db.AddRange(service, appointment);
        }
        await db.SaveChangesAsync();
        var network = Environment.GetEnvironmentVariable("AYARLA_ACCEPTANCE_RUNTIME") == "1";
        _factory = new TestApiFactory(_connectionString, network);
        if (network) _factory.UseKestrel(5185);
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri(network ? "http://localhost:5185" : "https://localhost"), AllowAutoRedirect = false
        });
        using var scope = _factory.Services.CreateScope();
        var actual = new SqlConnectionStringBuilder(scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetConnectionString());
        var expected = new SqlConnectionStringBuilder(_connectionString);
        Assert.Equal(expected.InitialCatalog, actual.InitialCatalog);
        Assert.Equal(expected.DataSource, actual.DataSource);
    }

    [SqlHttpFact]
    public async Task Password_only_owner_can_read_every_reported_endpoint_with_real_tenant_data()
    {
        var auth = await LoginAsync("first-owner", _first.Id);
        Assert.False(auth.EmailVerified);
        Assert.False(auth.BusinessOwnerAssuranceRequired);
        SetToken(auth.AccessToken);
        foreach (var path in OwnerPaths)
        {
            var response = await _client.GetAsync(path);
            Assert.True(response.IsSuccessStatusCode,
                $"{path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        }
        var profile = await _client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/business/profile");
        Assert.Equal(_first.Name, profile.GetProperty("businessName").GetString());
        var staff = await _client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/employee");
        Assert.Equal("first-staff", Assert.Single(staff.EnumerateArray()).GetProperty("firstName").GetString());
        await AssertReportsAsync(900m, "first-staff");
    }

    [SqlHttpFact]
    public async Task Consecutive_owner_requests_and_tenant_filters_never_leak_another_business()
    {
        var first = await LoginAsync("first-owner", _first.Id);
        var second = await LoginAsync("second-owner", _second.Id);
        foreach (var auth in new[] { first, second, first })
        {
            SetToken(auth.AccessToken);
            var response = await _client.GetAsync("/api/business/profile");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var profile = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            Assert.Equal(auth.TenantId == _first.Id ? _first.Name : _second.Name,
                profile.GetProperty("businessName").GetString());
            var staff = await _client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/employee");
            Assert.Equal(auth.TenantId == _first.Id ? "first-staff" : "second-staff",
                Assert.Single(staff.EnumerateArray()).GetProperty("firstName").GetString());
            await AssertReportsAsync(auth.TenantId == _first.Id ? 900m : 2200m,
                auth.TenantId == _first.Id ? "first-staff" : "second-staff");
        }
        SetToken(first.AccessToken);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/employee/{_otherEmployee.Id}")).StatusCode);
    }

    [SqlHttpFact]
    public async Task Missing_authentication_customer_and_unowned_or_missing_tenant_are_rejected()
    {
        foreach (var path in OwnerPaths)
            Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(path)).StatusCode);
        SetToken((await LoginAsync("customer")).AccessToken);
        foreach (var path in OwnerPaths)
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(path)).StatusCode);
        var owner = await LoginAsync("first-owner", _first.Id);
        SetToken(MembershipToken(owner, _first.Id, DateTimeOffset.UtcNow.AddHours(-1)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/business/profile")).StatusCode);
        // A signed token alone must not manufacture membership. Keep the active session claims.
        foreach (var tenant in new Guid?[] { _second.Id, null })
        {
            SetToken(MembershipToken(owner, tenant));
            foreach (var path in OwnerPaths)
                Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(path)).StatusCode);
        }
    }

    [SqlHttpFact]
    public async Task Revoked_family_and_changed_security_revision_still_reject_access_tokens()
    {
        var revoked = await LoginAsync("first-owner", _first.Id);
        SetToken(revoked.AccessToken);
        var revoke = await _client.PostAsJsonAsync("/api/auth/revoke", new { revoked.RefreshToken });
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        foreach (var path in OwnerPaths)
            Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(path)).StatusCode);

        var changed = await LoginAsync("first-owner", _first.Id);
        await using (var db = CreateContext())
        {
            var user = await db.Users.SingleAsync(x => x.Id == _owner.Id);
            user.SecurityRevision++;
            await db.SaveChangesAsync();
        }
        SetToken(changed.AccessToken);
        foreach (var path in OwnerPaths)
            Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(path)).StatusCode);
    }

    private static readonly string[] OwnerPaths =
    [
        "/api/business/profile", "/api/employee",
        "/api/analytics/stats?startDate=2026-09-08&endDate=2026-10-07",
        "/api/analytics/performance?startDate=2026-09-08&endDate=2026-10-07",
        "/api/dashboard/appointments", "/api/queue/staff/entries",
        "/api/attendance/qr", "/api/attendance/shifts?date=2026-10-07"
    ];

    private async Task<AuthResponseDto> LoginAsync(string user, Guid? tenant = null)
    {
        _client.DefaultRequestHeaders.Authorization = null;
        var response = await _client.PostAsJsonAsync("/api/auth/login",
            new LoginDto { Email = user + "@ayarla.test", Password = Password, TenantId = tenant });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AuthResponseDto>())!;
    }

    private void SetToken(string token) => _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private async Task AssertReportsAsync(decimal price, string staff)
    {
        var stats = await _client.GetFromJsonAsync<System.Text.Json.JsonElement>(OwnerPaths[2]);
        Assert.Equal(1, stats.GetProperty("totalAppointments").GetInt32());
        Assert.Equal(price, stats.GetProperty("totalRevenue").GetDecimal());
        var performance = await _client.GetFromJsonAsync<System.Text.Json.JsonElement>(OwnerPaths[3]);
        var item = Assert.Single(performance.EnumerateArray());
        Assert.Equal(staff + " HTTP test", item.GetProperty("employeeName").GetString());
        Assert.Equal(price, item.GetProperty("revenueGenerated").GetDecimal());
        var appointments = await _client.GetFromJsonAsync<System.Text.Json.JsonElement>(OwnerPaths[4]);
        var appointment = Assert.Single(appointments.EnumerateArray());
        Assert.Equal(staff + " HTTP test", appointment.GetProperty("employeeName").GetString());
        Assert.Equal(price, appointment.GetProperty("totalPrice").GetDecimal());
        Assert.Equal("HTTP test service", appointment.GetProperty("serviceName").GetString());
    }

    private string MembershipToken(AuthResponseDto auth, Guid? tenant, DateTimeOffset? issuedAt = null)
    {
        var token = new JwtSecurityTokenHandler().ReadJwtToken(auth.AccessToken);
        var family = Guid.Parse(token.Claims.Single(c => c.Type == "session_family").Value);
        var options = _factory!.Services.GetRequiredService<JwtOptions>();
        return new JwtProvider(options, issuedAt is { } time ? new FixedTime(time) : TimeProvider.System).GenerateAccessToken(auth.UserId,
            auth.Email, [UserRole.BusinessOwner], tenant, family, 0, false).Token;
    }

    private static AppUser NewUser(string name) => new()
    {
        FirstName = name, LastName = "HTTP test", Email = name + "@ayarla.test",
        NormalizedEmail = (name + "@ayarla.test").ToUpperInvariant(),
        PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password, workFactor: 4)
    };

    private static Business NewBusiness(Tenant tenant, AppUser owner) => new()
    {
        TenantId = tenant.Id, OwnerId = owner.Id, Name = tenant.Name, Category = "Test",
        City = "Synthetic", District = "Synthetic", Neighborhood = "Synthetic", Street = "Test street",
        AddressDetail = "Test only", Location = new Point(0, 0) { SRID = 4326 }
    };

    private AppDbContext CreateContext() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlServer(_connectionString, sql => sql.UseNetTopologySuite()).Options, new EmptyTenant());

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        try
        {
            if (_factory is not null) await _factory.DisposeAsync();
        }
        finally
        {
            await DeleteTestDatabaseAsync();
        }
    }

    private async Task DeleteTestDatabaseAsync()
    {
        var catalog = new SqlConnectionStringBuilder(_connectionString).InitialCatalog;
        if (!catalog.StartsWith(DatabasePrefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(catalog[DatabasePrefix.Length..], "N", out _))
            throw new InvalidOperationException("Refusing cleanup of a non-test database.");
        await using var cleanup = CreateContext();
        await cleanup.Database.EnsureDeletedAsync();
    }

    private sealed class EmptyTenant : ITenantService { public Guid? GetTenantId() => null; }
    private sealed class FixedTime(DateTimeOffset time) : TimeProvider { public override DateTimeOffset GetUtcNow() => time; }

    private sealed class TestApiFactory(string connection, bool network = false) : WebApplicationFactory<Program>
    {
        protected override IHost CreateHost(IHostBuilder builder)
        {
            // Host configuration is present before Program reads settings. Never use the development DB.
            builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connection,
                ["JwtSettings:SecretKey"] = "synthetic-http-test-signing-key-not-for-production-12345",
                ["AttendanceQr:SigningKey"] = "synthetic-http-test-qr-key-not-for-production-123456789",
                ["AccountEmail:Provider"] = "DevelopmentSink",
                ["AccountEmail:DeliveryEnabled"] = "false",
                ["BusinessOwnerAccess:RequireVerifiedAccount"] = "false"
            }));
            return base.CreateHost(builder);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureLogging(logging => logging.ClearProviders());
            builder.ConfigureTestServices(services =>
            {
                // No SMTP, push, background reconciliations, or persistent local key files in tests.
                foreach (var descriptor in services.Where(x => x.ServiceType == typeof(IHostedService)).ToArray())
                    if (!network || descriptor.ImplementationType?.Name != "GenericWebHostService") services.Remove(descriptor);
                services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
            });
        }
    }
}

public sealed class SqlHttpFactAttribute : FactAttribute
{
    public SqlHttpFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AYARLA_TEST_SQLSERVER")))
            Skip = "Set AYARLA_TEST_SQLSERVER to run isolated SQL Server HTTP regression tests.";
    }
}
