using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Infrastructure.Authentication;
using Ayarla.Infrastructure.Persistence;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Persistence.Repositories;
using Ayarla.WebAPI.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Infrastructure.Services;
using Ayarla.WebAPI.Authorization;
using Scalar.AspNetCore;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi;
using System.Threading.RateLimiting;
using Ayarla.Infrastructure.Attendance;
using Ayarla.WebAPI.Hubs;
using Ayarla.WebAPI.Realtime;
using Microsoft.AspNetCore.SignalR;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.WebAPI.BackgroundJobs;
using Ayarla.WebAPI.Errors;
using Ayarla.WebAPI.Middleware;
using Hangfire;
using Hangfire.SqlServer;
using Microsoft.AspNetCore.DataProtection;
using Ayarla.WebAPI.Versioning;
using Ayarla.WebAPI.Demo;
using Ayarla.Infrastructure.Demo;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Ayarla.WebAPI.Hosting;

// Deployment bootstrap has no application services, database or credentials.
// Discover the actual gateway hop before trusting any forwarded headers.
if (await PortfolioIngressProbe.TryRunAsync(args)) return;

const string clientCorsPolicy = "ClientApplications";

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection is required. Configure it with .NET User Secrets or environment variables.");
}

var jwtOptions = builder.Configuration
    .GetSection(JwtOptions.SectionName)
    .Get<JwtOptions>() ?? new JwtOptions();
var demoOptions = builder.Configuration.GetSection(DemoOptions.SectionName).Get<DemoOptions>() ?? new();
demoOptions.Validate(connectionString);
var hostingOptions = builder.Configuration.GetSection(PortfolioHostingOptions.SectionName).Get<PortfolioHostingOptions>() ?? new();
hostingOptions.Validate(builder.Environment, demoOptions.Enabled, connectionString, builder.Configuration["AllowedHosts"]);
var businessOwnerAccessOptions = builder.Configuration
    .GetSection(BusinessOwnerAccessOptions.SectionName)
    .Get<BusinessOwnerAccessOptions>() ?? new BusinessOwnerAccessOptions();
// Configuration cannot grant this bypass on a normal installation.
businessOwnerAccessOptions.IsIsolatedPortfolioDemo = demoOptions.Enabled;
businessOwnerAccessOptions.Validate(builder.Environment.IsDevelopment());
if (string.IsNullOrWhiteSpace(jwtOptions.SecretKey) || Encoding.UTF8.GetByteCount(jwtOptions.SecretKey) < 32)
{
    throw new InvalidOperationException(
        "JwtSettings:SecretKey is required and must contain at least 32 bytes. Configure it outside tracked settings files.");
}

var attendanceQrOptions = builder.Configuration
    .GetSection(AttendanceQrOptions.SectionName)
    .Get<AttendanceQrOptions>() ?? new AttendanceQrOptions();
var noShowOptions = builder.Configuration
    .GetSection(AppointmentNoShowOptions.SectionName)
    .Get<AppointmentNoShowOptions>() ?? new AppointmentNoShowOptions();
var appointmentLifecycleOptions = builder.Configuration
    .GetSection(AppointmentLifecycleOptions.SectionName)
    .Get<AppointmentLifecycleOptions>() ?? new AppointmentLifecycleOptions();
var queueLifecycleOptions = builder.Configuration
    .GetSection(QueueLifecycleOptions.SectionName)
    .Get<QueueLifecycleOptions>() ?? new QueueLifecycleOptions();
var businessLocationOptions = builder.Configuration
    .GetSection(BusinessLocationVerificationOptions.SectionName)
    .Get<BusinessLocationVerificationOptions>() ?? new BusinessLocationVerificationOptions();
var geocoderBaseUri = businessLocationOptions.GetGeocoderBaseUri();
if (string.IsNullOrWhiteSpace(jwtOptions.Issuer) || string.IsNullOrWhiteSpace(jwtOptions.Audience))
{
    throw new InvalidOperationException("JwtSettings:Issuer and JwtSettings:Audience are required.");
}
if (jwtOptions.AccessTokenExpiryMinutes <= 0 || jwtOptions.RefreshTokenExpiryDays <= 0)
{
    throw new InvalidOperationException("JWT access and refresh token lifetimes must be positive.");
}
if (noShowOptions.GracePeriodMinutes is < 1 or > 240 ||
    noShowOptions.BatchSize is < 1 or > 1000)
{
    throw new InvalidOperationException(
        "No-show grace period must be 1-240 minutes and batch size must be 1-1000.");
}
if (appointmentLifecycleOptions.PendingApprovalSlaMinutes is < 1 or > 10080 ||
    appointmentLifecycleOptions.CustomerCancellationCutoffMinutes is < 0 or > 10080 ||
    appointmentLifecycleOptions.ExpiryBatchSize is < 1 or > 1000)
{
    throw new InvalidOperationException(
        "Appointment lifecycle SLA/cutoff must be within 0-10080 minutes and batch size within 1-1000.");
}
if (businessLocationOptions.TokenLifetimeMinutes is < 1 or > 60 ||
    businessLocationOptions.MaxDeviceAccuracyMeters is < 10 or > 5000 ||
    businessLocationOptions.MaxDeviceDistanceMeters is < 100 or > 20000)
{
    throw new InvalidOperationException(
        "Business location verification settings are outside the supported limits.");
}
if (queueLifecycleOptions.CalledTimeoutMinutes is < 1 or > 120 ||
    queueLifecycleOptions.BatchSize is < 1 or > 1000)
{
    throw new InvalidOperationException(
        "Queue called timeout must be 1-120 minutes and batch size must be 1-1000.");
}

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(demoOptions);
builder.Services.AddSingleton<DemoWorkspaceCatalog>();
builder.Services.AddScoped<DemoWorkspaceContext>();
builder.Services.AddScoped<IDemoWorkspace>(sp => sp.GetRequiredService<DemoWorkspaceContext>());
builder.Services.AddScoped<DemoCommandGuard>();
builder.Services.AddScoped<DemoConnectionInterceptor>();
builder.Services.AddMemoryCache();
builder.Services.AddDataProtection().SetApplicationName("Ayarla");
builder.Services.AddPortfolioHosting(hostingOptions);
builder.Services.AddSingleton(jwtOptions);
builder.Services.AddSingleton(businessOwnerAccessOptions);
builder.Services.AddSingleton(attendanceQrOptions);
builder.Services.AddSingleton(noShowOptions);
builder.Services.AddSingleton(appointmentLifecycleOptions);
builder.Services.AddSingleton(queueLifecycleOptions);
builder.Services.AddSingleton(businessLocationOptions);
builder.Services.AddSingleton(TimeProvider.System);
if (demoOptions.Enabled) builder.Services.AddScoped<IAttendanceQrTokenProvider, DemoQrTokenProvider>();
else builder.Services.AddSingleton<IAttendanceQrTokenProvider, HmacAttendanceQrTokenProvider>();
builder.Services.AddSingleton<AttendanceQrSubscriptionRegistry>();
builder.Services.AddSingleton<IUserIdProvider, SubjectUserIdProvider>();
if (!demoOptions.Enabled) builder.Services.AddHostedService<AttendanceQrBroadcastService>();
else
{
    builder.Services.AddHostedService<DemoBackgroundService>();
    builder.Services.AddHostedService<DemoPoolBackgroundService>();
}
builder.Services.AddScoped<ITenantService, CurrentTenantService>();
builder.Services.AddScoped<IJwtProvider, JwtProvider>();
builder.Services.AddScoped<IRefreshTokenProvider, RefreshTokenProvider>();
builder.Services.AddScoped<IIdentityRepository, IdentityRepository>();
builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<AccountSecurityService>();
builder.Services.AddScoped<IAccountSecurityService>(sp => sp.GetRequiredService<AccountSecurityService>());
if (demoOptions.Enabled) builder.Services.AddScoped<ISecuritySecretProtector, DemoSecuritySecretProtector>();
else builder.Services.AddSingleton<ISecuritySecretProtector, SecuritySecretProtector>();
builder.Services.AddScoped<IAccountEmailQueue, AccountEmailQueue>();
builder.Services.AddScoped<AccountEmailDispatcher>();
builder.Services.AddScoped<AccountEmailRetentionJob>();
builder.Services.AddScoped<AccountEmailDispatchCoordinator>();
var accountEmailOptions = builder.Configuration.GetSection(AccountEmailOptions.SectionName)
    .Get<AccountEmailOptions>() ?? new AccountEmailOptions();
if (demoOptions.Enabled)
{
    // Do not load a real provider or require an SMTP credential on public demo.
    accountEmailOptions.Provider = AccountEmailOptions.DevelopmentProvider;
    accountEmailOptions.DeliveryEnabled = false;
}
if (string.IsNullOrWhiteSpace(accountEmailOptions.ClientBaseUrl) && builder.Environment.IsDevelopment())
    accountEmailOptions.ClientBaseUrl = "http://localhost:8081";
accountEmailOptions.Validate(builder.Environment.IsDevelopment(), demoOptions.Enabled);
builder.Services.AddSingleton(accountEmailOptions);
if (accountEmailOptions.Provider == AccountEmailOptions.DevelopmentProvider)
    builder.Services.AddSingleton<IAccountEmailTransport, DevelopmentEmailSink>();
else
    builder.Services.AddSingleton<IAccountEmailTransport, GmailAccountEmailTransport>();
builder.Services.AddScoped<IBusinessService, BusinessService>();
builder.Services.AddScoped<IBusinessProfileManager, BusinessProfileManager>();
builder.Services.AddScoped<IEmployeeService, EmployeeService>();
builder.Services.AddScoped<EmployeeInvitationService>();
builder.Services.AddScoped<BusinessTrustService>();
builder.Services.AddScoped<ModerationService>();
builder.Services.AddScoped<IEmployeePortalService, EmployeePortalService>();
builder.Services.AddScoped<IEmployeeServiceManager, EmployeeServiceManager>();
builder.Services.AddScoped<IEmployeeScheduleManager, EmployeeScheduleManager>();
builder.Services.AddScoped<IBusinessOperationsManager, BusinessOperationsManager>();
builder.Services.AddScoped<IDiscoveryManager, DiscoveryManager>();
builder.Services.AddScoped<IMarketplaceManager, MarketplaceManager>();
builder.Services.AddScoped<SlotWaitlistJob>();
builder.Services.AddScoped<AppointmentManager>();
builder.Services.AddScoped<IAppointmentManager>(sp => sp.GetRequiredService<AppointmentManager>());
builder.Services.AddScoped<IAppointmentOperationsManager>(sp => sp.GetRequiredService<AppointmentManager>());
builder.Services.AddScoped<IAppointmentLifecycleManager, AppointmentLifecycleManager>();
builder.Services.AddScoped<IDashboardManager, DashboardManager>();
builder.Services.AddScoped<IAnalyticsManager, AnalyticsManager>();
builder.Services.AddScoped<IReviewManager, ReviewManager>();
builder.Services.AddScoped<ISecurityAuditWriter, SecurityAuditWriter>();
builder.Services.AddScoped<IAttendanceManager, AttendanceManager>();
builder.Services.AddScoped<IChatManager, ChatManager>();
builder.Services.AddScoped<IAppointmentReminderScheduleService, AppointmentReminderScheduleService>();
builder.Services.AddScoped<IAppointmentReminderDispatcher, AppointmentReminderDispatcher>();
builder.Services.AddScoped<IAppointmentReminderQueryService, AppointmentReminderQueryService>();
builder.Services.AddScoped<IPlatformAdminService, PlatformAdminService>();
builder.Services.AddScoped<IQueueManager, QueueManager>();
builder.Services.AddScoped<IQueueLifecycleService, QueueLifecycleService>();
builder.Services.AddScoped<IAppointmentNoShowService, AppointmentNoShowService>();
builder.Services.AddScoped<IAppointmentPendingExpiryService, AppointmentPendingExpiryService>();
builder.Services.AddScoped<IPushDeviceService, PushDeviceService>();
builder.Services.AddScoped<IBusinessLocationVerificationService, BusinessLocationVerificationService>();
if (demoOptions.Enabled) builder.Services.AddSingleton<IAppointmentReminderJobScheduler, DemoReminderScheduler>();
else builder.Services.AddSingleton<IAppointmentReminderJobScheduler, HangfireAppointmentReminderJobScheduler>();
builder.Services.AddScoped<SignalRReminderNotificationGateway>();
builder.Services.AddScoped<DurableNotificationGateway>();
builder.Services.AddScoped<IReminderNotificationGateway>(services => services.GetRequiredService<DurableNotificationGateway>());
builder.Services.AddScoped<IUserPushNotificationGateway>(services => services.GetRequiredService<DurableNotificationGateway>());
builder.Services.AddScoped<INotificationInboxService, NotificationInboxService>();
builder.Services.AddSingleton<NotificationPresence>();
if (demoOptions.Enabled) builder.Services.AddScoped<INotificationPresence, DemoNotificationPresence>();
else builder.Services.AddSingleton<INotificationPresence>(sp => sp.GetRequiredService<NotificationPresence>());
builder.Services.AddScoped<INotificationRealtimeGateway, NotificationInboxRealtimeGateway>();
builder.Services.AddHttpClient<NotificationOutboxProcessor>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
    var accessToken = builder.Configuration["ExpoPush:AccessToken"];
    if (!string.IsNullOrWhiteSpace(accessToken))
    {
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
    }
});
builder.Services.AddHttpClient<IBusinessAddressCatalog, TurkiyeAddressCatalogClient>(client =>
{
    client.BaseAddress = new Uri("https://api.turkiyeapi.dev/");
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddHttpClient<IAddressGeocoder, NominatimAddressGeocoder>(client =>
{
    client.BaseAddress = geocoderBaseUri;
    client.Timeout = TimeSpan.FromSeconds(15);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("Ayarla/1.0");
    client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("tr-TR");
});

if (!demoOptions.Enabled)
{
builder.Services.AddHangfire(configuration => configuration
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UseSqlServerStorage(connectionString, new SqlServerStorageOptions
    {
        SchemaName = "jobs",
        CommandBatchMaxTimeout = TimeSpan.FromMinutes(5),
        SlidingInvisibilityTimeout = TimeSpan.FromMinutes(5),
        QueuePollInterval = TimeSpan.Zero,
        UseRecommendedIsolationLevel = true,
        DisableGlobalLocks = true,
        TryAutoDetectSchemaDependentOptions = false
    }));
builder.Services.AddHangfireServer(options =>
{
    options.WorkerCount = Math.Clamp(Environment.ProcessorCount, 1, 4);
});
}

builder.Services.AddDbContext<AppDbContext>((sp, options) =>
{
    options.UseSqlServer(connectionString, sqlServer => sqlServer.UseNetTopologySuite());
    options.ReplaceService<IModelCacheKeyFactory, DemoModelCacheKeyFactory>();
    if (demoOptions.Enabled)
        options.AddInterceptors(sp.GetRequiredService<DemoCommandGuard>(), sp.GetRequiredService<DemoConnectionInterceptor>());
});

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtOptions.SecretKey)),
            NameClaimType = JwtRegisteredClaimNames.Sub,
            RoleClaimType = ClaimTypes.Role,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async tokenContext =>
            {
                var principal = tokenContext.Principal!;
                if (demoOptions.Enabled)
                {
                    if (!Guid.TryParse(principal.FindFirstValue(DemoSchema.Claim), out var workspaceId))
                    { tokenContext.Fail("Demo workspace claim required."); return; }
                    var http = tokenContext.HttpContext;
                    var lease = http.Items[DemoWorkspaceContext.ItemKey] as DemoWorkspaceLease;
                    // Browser WebSocket handshakes cannot attach custom headers. The
                    // JWT has already been cryptographically validated at this point.
                    if (lease is null && http.Request.Path.StartsWithSegments("/hubs"))
                        lease = await http.RequestServices.GetRequiredService<DemoWorkspaceCatalog>()
                            .FindTrustedAsync(workspaceId, http.RequestAborted);
                    if (lease is null || lease.Id != workspaceId)
                    { tokenContext.Fail("Demo visit expired or differs from session."); return; }
                    http.Items[DemoWorkspaceContext.ItemKey] = lease;
                }
                if (!Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId) ||
                    !Guid.TryParse(principal.FindFirstValue("session_family"), out var familyId) || familyId == Guid.Empty ||
                    !long.TryParse(principal.FindFirstValue("security_revision"), out var revision))
                {
                    tokenContext.Fail("Session security claims are required.");
                    return;
                }
                // Authentication has not installed Principal into HttpContext.User yet.
                // Keep platform/session lookups out of the request's tenant-scoped context,
                // so controllers capture the authenticated tenant after this event succeeds.
                await using var validationScope = tokenContext.HttpContext.RequestServices.CreateAsyncScope();
                var db = validationScope.ServiceProvider.GetRequiredService<AppDbContext>();
                var ct = tokenContext.HttpContext.RequestAborted;
                var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == userId, ct);
                var now = TimeProvider.System.GetUtcNow().UtcDateTime;
                if (user is null || user.SecurityRevision != revision ||
                    await db.RevokedSessionFamilies.AnyAsync(x => x.FamilyId == familyId, ct) ||
                    !await db.AuthSessions.AnyAsync(x => x.UserId == userId && x.FamilyId == familyId &&
                        x.SecurityRevision == revision && x.RevokedAtUtc == null && x.ExpiresAtUtc > now, ct))
                {
                    tokenContext.Fail("Session is no longer active.");
                    return;
                }
                var identity = (ClaimsIdentity)principal.Identity!;
                if (user.EmailVerifiedAtUtc is not null) identity.AddClaim(new Claim("email_verified", "true"));
                Guid? tenantId = Guid.TryParse(principal.FindFirstValue("tenant_id"), out var parsedTenant) ? parsedTenant : null;
                var roles = await db.UserRoleAssignments.AsNoTracking().Where(x => x.UserId == userId &&
                    (x.TenantId == null || x.TenantId == tenantId)).Select(x => x.Role.ToString()).ToListAsync(ct);
                foreach (var role in identity.FindAll(ClaimTypes.Role).ToArray())
                    if (!roles.Contains(role.Value)) identity.RemoveClaim(role);
            },
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) &&
                    context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAyarlaAuthorization(businessOwnerAccessOptions);

builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy(RateLimitPolicies.MediaUpload, context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.Identity?.Name ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { AutoReplenishment = true, PermitLimit = 10, QueueLimit = 0, Window = TimeSpan.FromMinutes(1) }));
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        var writer = context.HttpContext.RequestServices
            .GetRequiredService<ApiProblemDetailsWriter>();
        await writer.WriteForStatusAsync(
            context.HttpContext,
            StatusCodes.Status429TooManyRequests,
            cancellationToken);
    };
    options.AddPolicy(RateLimitPolicies.Identity, httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 10,
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(1)
            }));
    options.AddPolicy(RateLimitPolicies.Discovery, httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 120,
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(1)
            }));
});

var allowedClientOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>()?
    .Where(origin => Uri.TryCreate(origin, UriKind.Absolute, out _))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray() ?? [];
if (hostingOptions.Enabled && (allowedClientOrigins.Length != 1 ||
    allowedClientOrigins[0] != hostingOptions.ClientOrigin || accountEmailOptions.ClientBaseUrl != hostingOptions.ClientOrigin))
    throw new InvalidOperationException("Portfolio CORS and email links must use only the configured exact client origin.");
builder.Services.AddCors(options =>
{
    options.AddPolicy(clientCorsPolicy, policy =>
    {
        policy.AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()
            .WithExposedHeaders(CorrelationIdMiddleware.HeaderName, "Ayarla-Api-Version",
                "Ayarla-Supported-Api-Versions", "Ayarla-Legacy-Api", "Retry-After");

        if (allowedClientOrigins.Length > 0)
        {
            policy.WithOrigins(allowedClientOrigins);
        }
        else
        {
            policy.SetIsOriginAllowed(_ => false);
        }
    });
});

builder.Services.AddAyarlaProblemDetails();
builder.Services.AddControllers(options => options.Conventions.Add(new ApiV1RouteConvention()));
builder.Services.AddSingleton<LiveRealtimeSessions>();
builder.Services.AddSingleton<LiveSessionHubFilter>();
builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 32 * 1024;
    options.AddFilter<LiveSessionHubFilter>();
});
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, context, cancellationToken) =>
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();

        var scheme = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
        };

        document.Components.SecuritySchemes.Add("Bearer", scheme);

        var requirement = new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
        };

        if (document.Paths != null)
        {
            foreach (var path in document.Paths.Values)
            {
                if (path.Operations != null)
                {
                    foreach (var operation in path.Operations.Values)
                    {
                        operation.Security ??= new List<OpenApiSecurityRequirement>();
                        operation.Security.Add(requirement);
                    }
                }
            }
        }

        return Task.CompletedTask;
    });
});

var app = builder.Build();

if (demoOptions.Enabled)
{
    // Fail closed before accepting traffic/starting workers. This is NOT executed
    // by builds or the SQL generator; it only runs on a future demo API start.
    await app.Services.GetRequiredService<DemoWorkspaceCatalog>().ValidateRuntimeAsync(CancellationToken.None);
    _ = new HmacAttendanceQrTokenProvider(attendanceQrOptions, TimeProvider.System);
}

if (!accountEmailOptions.DeliveryEnabled)
    app.Logger.LogWarning("Account email delivery is paused. Queued messages will not be sent until delivery is enabled and the API is restarted.");
else
    app.Logger.LogInformation("Account email delivery enabled. Provider: {Provider}; Gmail SMTP TLS port: {SmtpPort}.",
        accountEmailOptions.Provider, accountEmailOptions.Provider == AccountEmailOptions.GmailProvider
            ? accountEmailOptions.Gmail.SmtpPort : (int?)null);
if (!businessOwnerAccessOptions.RequireVerifiedAccount)
    app.Logger.LogWarning("Development-only business owner account assurance is disabled; platform admin and publication checks remain enabled.");

app.UseAyarlaProblemDetails();
app.UsePortfolioHosting(hostingOptions);
app.UseMiddleware<ApiCompatibilityMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();

app.UseCors(clientCorsPolicy);
app.UseMiddleware<DemoWorkspaceMiddleware>();
app.UseAuthentication();
app.UseRateLimiter();
app.UseMiddleware<TrustSuspensionMiddleware>();
app.UseAuthorization();

app.MapControllers();
app.MapHub<AttendanceQrHub>(
    "/hubs/attendance-qr",
    options => options.CloseOnAuthenticationExpiration = true);
app.MapHub<ChatHub>(
    "/hubs/chat",
    options => options.CloseOnAuthenticationExpiration = true);
app.MapHub<NotificationHub>(
    "/hubs/notifications",
    options => options.CloseOnAuthenticationExpiration = true);
app.MapHub<NotificationInboxHub>(
    "/hubs/inbox",
    options => options.CloseOnAuthenticationExpiration = true);
if (!demoOptions.Enabled) app.MapHangfireDashboard(
        "/ops/jobs",
        new DashboardOptions
        {
            Authorization = [new PlatformAdminDashboardAuthorizationFilter()]
        })
    .RequireAuthorization(AuthorizationPolicies.PlatformAdmin);

if (!demoOptions.Enabled)
using (var scope = app.Services.CreateScope())
{
    var recurringJobs = scope.ServiceProvider.GetRequiredService<IRecurringJobManager>();
    recurringJobs.AddOrUpdate<SlotWaitlistJob>("slot-waitlist", service => service.ProcessAsync(CancellationToken.None),
        "* * * * *", new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
    recurringJobs.AddOrUpdate<AccountEmailRetentionJob>(
        "account-email-retention", service => service.ProcessAsync(CancellationToken.None),
        "* * * * *", new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
    recurringJobs.AddOrUpdate<AccountEmailDispatcher>(
        "account-email-outbox", service => service.ProcessAsync(CancellationToken.None),
        "* * * * *", new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
    recurringJobs.AddOrUpdate<NotificationOutboxProcessor>(
        "notification-outbox", service => service.ProcessAsync(CancellationToken.None),
        "* * * * *", new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
    recurringJobs.AddOrUpdate<NotificationOutboxProcessor>(
        "notification-receipts", service => service.CheckReceiptsAsync(CancellationToken.None),
        "* * * * *", new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
    recurringJobs.AddOrUpdate<IAppointmentReminderScheduleService>(
        "appointment-reminder-reconciliation",
        service => service.ReconcileAsync(CancellationToken.None),
        "*/5 * * * *",
        new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
    recurringJobs.AddOrUpdate<IAppointmentNoShowService>(
        "appointment-no-show-automation",
        service => service.ProcessOverdueAsync(CancellationToken.None),
        "*/5 * * * *",
        new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
    recurringJobs.AddOrUpdate<IAppointmentPendingExpiryService>(
        "appointment-pending-expiry",
        service => service.ProcessExpiredAsync(CancellationToken.None),
        "*/5 * * * *",
        new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
    recurringJobs.AddOrUpdate<IQueueLifecycleService>(
        "queue-lifecycle-reconciliation",
        service => service.ReconcileAsync(CancellationToken.None),
        "* * * * *",
        new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
}

app.Run();

// Expose the real HTTP pipeline to integration tests without replacing authentication.
public partial class Program { }
