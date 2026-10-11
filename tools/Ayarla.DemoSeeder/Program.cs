using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ayarla.Application.DTOs.Discovery;
using Ayarla.Application.Interfaces;
using Ayarla.DemoSeeder;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Domain.Marketplace;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using SkiaSharp;

// Opt-in local tooling, never called by WebAPI, migrations, or application startup.
const string connection = "Server=localhost\\SQLEXPRESS;Database=Ayarla;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;";
if (!args.Contains("--confirm-local-demo") ||
    Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") != "Development" ||
    args.Any(x => x is not ("--confirm-local-demo" or "--migrate-only")))
    throw new InvalidOperationException("Set DOTNET_ENVIRONMENT=Development and explicitly pass --confirm-local-demo. Only --migrate-only is optional.");
var workspace = Path.GetFullPath(Directory.GetCurrentDirectory());
if (!File.Exists(Path.Combine(workspace, "Ayarla.slnx")))
    throw new InvalidOperationException("Run from the Ayarla repository root.");
var cs = new SqlConnectionStringBuilder(connection);
if (cs.DataSource != "localhost\\SQLEXPRESS" || cs.InitialCatalog != "Ayarla" || !cs.IntegratedSecurity)
    throw new InvalidOperationException("Only the local Ayarla Windows-auth database is supported.");
var options = new DbContextOptionsBuilder<AppDbContext>()
    .UseSqlServer(connection, sql => sql.UseNetTopologySuite().CommandTimeout(180)).Options;
await using var db = new AppDbContext(options, new NoTenant());
await db.Database.MigrateAsync();
Console.WriteLine($"Local Ayarla migrations applied: {(await db.Database.GetAppliedMigrationsAsync()).Count()}.");
if (args.Contains("--migrate-only")) return;
if (await db.Users.IgnoreQueryFilters().AnyAsync() || await db.Businesses.IgnoreQueryFilters().AnyAsync() ||
    await db.Tenants.IgnoreQueryFilters().AnyAsync())
    throw new InvalidOperationException("Seeding requires an empty application database. No existing records were changed; this tool never drops a database.");

var catalog = DemoCatalog.Businesses;
if (catalog.Length != 8 || catalog.Count(x => x.City == "Giresun") != 5 ||
    new[] { "Ankara", "İstanbul", "İzmir" }.Any(city => catalog.Count(x => x.City == city) != 1) ||
    catalog.Any(x => x.Staff.Length != 4 || x.Services.Length != 6 || !MarketplaceCatalog.IsCategory(x.Category)))
    throw new InvalidOperationException("Invalid demo catalog distribution.");
var assetDirectory = Path.Combine(workspace, "tools", "Ayarla.DemoSeeder", "assets");
// Decode all photos before creating any records; ingest only freshly encoded pixels.
var photos = catalog.ToDictionary(x => x.Slug, x => new[]
{
    ReadPhoto(Path.Combine(assetDirectory, x.Slug + "-cover.png")),
    ReadPhoto(Path.Combine(assetDirectory, x.Slug + "-gallery.png"))
});
var now = DateTime.UtcNow;
var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, zone));
var password = "Demo!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)) + "a";
var passwordHash = BCrypt.Net.BCrypt.HashPassword(password);
var accounts = new List<(string Role, string Context, AppUser User)>();
var manifest = new List<object>();
var customerVisits = new Dictionary<Guid, List<(DateTime Start, DateTime End)>>();
var artifactDirectory = Path.Combine(workspace, "artifacts", "runtime");
Directory.CreateDirectory(artifactDirectory);
var credentialPath = Path.Combine(artifactDirectory, "demo-accounts.md");
var manifestPath = Path.Combine(artifactDirectory, "demo-dataset.json");
if (File.Exists(credentialPath) || File.Exists(manifestPath))
    throw new InvalidOperationException("Existing demo account artifacts must be preserved or renamed before creating a new dataset.");

await using var transaction = await db.Database.BeginTransactionAsync();
AppUser NewUser(string first, string last, string email, string role, string context)
{
    var user = new AppUser { FirstName = first, LastName = last, Email = email,
        NormalizedEmail = email.ToUpperInvariant(), PasswordHash = passwordHash,
        EmailVerifiedAtUtc = now, CreatedAt = now.AddDays(-60) };
    db.Users.Add(user);
    db.UserRoleAssignments.Add(UserRoleAssignment.Create(user.Id, UserRole.Customer));
    accounts.Add((role, context, user));
    return user;
}
DateTime Utc(DateOnly date, TimeOnly time) => TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(time), zone);
var manualCustomer = NewUser("Demo", "Müşteri", "musteri@ayarla.test", "Müşteri", "Genel manuel kontrol");
string[] customerFirst = ["Deniz", "Eylül", "Barış", "Ceren", "Özgür", "Nil"];
string[] customerLast = ["Aksu", "Koral", "Uysal", "Erdem", "Yazıcı", "Gür"];
string[] comments =
[
    "Demo yorum: randevu saatinde başladık, süreç ve fiyat baştan açıklandı. Ortam temiz ve ekip ilgiliydi.",
    "Demo yorum: beklentim önce dinlendi, hizmetten memnun kaldım. Tekrar tercih ederim.",
    "Demo yorum: ekip nazikti ve hazırlık düzenliydi. Bekleme alanı rahat; ulaşım bilgisi işe yaradı.",
    "Demo yorum: hizmet özenliydi. Yoğun saatte birkaç dakika bekledim, ekip bunu önceden haber verdi.",
    "Demo yorum: ilk ziyaretimde seçenekler anlaşılır biçimde anlatıldı. Genel deneyim olumluydu.",
    "Demo yorum: randevu ve mesajlaşma sayesinde ziyaretimi kolayca planladım. Ekibe teşekkürler."
];

for (var businessIndex = 0; businessIndex < catalog.Length; businessIndex++)
{
    var spec = catalog[businessIndex];
    var tenant = Tenant.Create(spec.Name, "demo-" + spec.Slug);
    db.Tenants.Add(tenant);
    var owner = NewUser(spec.OwnerFirst, spec.OwnerLast, spec.Slug + ".owner@ayarla.test", "İşletme sahibi", spec.Name);
    db.UserRoleAssignments.Add(UserRoleAssignment.Create(owner.Id, UserRole.BusinessOwner, tenant.Id));
    var business = new Business
    {
        TenantId = tenant.Id, OwnerId = owner.Id, Name = spec.Name, CategoryId = spec.Category,
        Category = MarketplaceCatalog.Categories.Single(x => x.Id == spec.Category).Label,
        City = spec.City, District = spec.District, Neighborhood = spec.Neighborhood,
        Street = "Kurgusal Demo Sokağı", AddressDetail = $"Eğitim verisi: No {businessIndex + 10}, zemin kat. Gerçek işletme adresi değildir.",
        Location = new Point(spec.Longitude, spec.Latitude) { SRID = 4326 },
        TimeZoneId = "Europe/Istanbul", Description = "KURGUSAL DEMO İŞLETME — " + spec.Description,
        Amenities = spec.Amenities, WebsiteUrl = $"https://{spec.Slug}.example.com",
        // No invented dialable telephone or real social-media profile.
        Phone = null, InstagramUrl = null,
        VerificationStatus = BusinessVerificationStatus.Verified,
        VerificationChangedAtUtc = now,
        VerificationReason = "Yalnız yerel eğitim/demo veri seti. Gerçek işletme onayı veya adres doğrulaması değildir.",
        VerificationEvidence = "LocalDemoSeeder:v1; synthetic business, people, address and AI-generated photos.",
        CreatedAt = now.AddDays(-60)
    };
    db.Businesses.Add(business);
    for (var day = 0; day < 7; day++)
    {
        var weekday = (DayOfWeek)day;
        business.OpeningHours.Add(spec.ClosedDay == weekday ? BusinessOpeningHour.CreateClosed(business.Id, weekday) :
            BusinessOpeningHour.CreateOpen(business.Id, weekday, new TimeOnly(spec.Opens, 0),
                new TimeOnly(weekday == DayOfWeek.Sunday ? Math.Min(spec.Closes, 18) : spec.Closes, 0)));
    }
    var logo = AddMedia(business, "logo", DrawBadge(spec.Initials, spec.Color), "image/png");
    business.LogoUrl = "/api/marketplace/media/" + logo.Id;
    AddMedia(business, "cover", photos[spec.Slug][0], "image/jpeg");
    AddMedia(business, "gallery", photos[spec.Slug][1], "image/jpeg");
    var customers = Enumerable.Range(0, 6).Select(i => NewUser(customerFirst[i], customerLast[(i + businessIndex) % 6],
        $"{spec.Slug}.customer{i + 1}@ayarla.test", "Örnek müşteri", spec.Name)).ToArray();
    var ratings = new List<int>();
    var employeeManifest = new List<object>();
    for (var staffIndex = 0; staffIndex < spec.Staff.Length; staffIndex++)
    {
        var staffSpec = spec.Staff[staffIndex];
        var staffUser = NewUser(staffSpec.First, staffSpec.Last, $"{spec.Slug}.staff{staffIndex + 1}@ayarla.test", "Çalışan", spec.Name);
        db.UserRoleAssignments.Add(UserRoleAssignment.Create(staffUser.Id, UserRole.Employee, tenant.Id));
        var employee = Employee.Create(tenant.Id, staffUser.Id, staffSpec.Title);
        employee.Biography = "Kurgusal demo ekip üyesi. " + staffSpec.Biography;
        employee.SetOperationPermissions(staffIndex == 0 ? BusinessPermission.ViewCalendar | BusinessPermission.ManageCalendar |
            BusinessPermission.ManageSchedules : BusinessPermission.ViewCalendar, now);
        db.Employees.Add(employee);
        // Initials are explicit identity badges, not misleading portraits of real people.
        AddMedia(business, "employee", DrawBadge(staffSpec.First[..1] + staffSpec.Last[..1], spec.Color), "image/png", employee.Id);
        var services = staffSpec.Services.Select(index =>
        {
            var s = spec.Services[index];
            var service = EmployeeService.CreateApproved(tenant.Id, employee.Id, s.Name, s.Minutes, s.Buffer, s.Price);
            service.Description = s.Description;
            db.EmployeeServices.Add(service);
            return service;
        }).ToArray();
        var days = new List<DateOnly>();
        var template = new WeeklyScheduleTemplate { TenantId = tenant.Id, EmployeeId = employee.Id,
            Name = "Standart haftalık program — demo" };
        for (var day = 0; day < 7; day++)
        {
            if (!Works((DayOfWeek)day, spec, staffIndex)) continue;
            var (start, end) = Window((DayOfWeek)day, spec, staffIndex);
            foreach (var (a, b) in new[] { (start, new TimeOnly(13, 30)), (new TimeOnly(14, 30), end) })
                template.Days.Add(new WeeklyScheduleDay { TenantId = tenant.Id, TemplateId = template.Id,
                    DayOfWeek = day, StartsAt = a, EndsAt = b });
        }
        db.WeeklyScheduleTemplates.Add(template);
        for (var offset = -35; offset <= 60; offset++)
        {
            var date = today.AddDays(offset);
            if (!Works(date.DayOfWeek, spec, staffIndex)) continue;
            days.Add(date);
            var (start, end) = Window(date.DayOfWeek, spec, staffIndex);
            db.EmployeeSchedules.AddRange(
                EmployeeSchedule.Create(tenant.Id, employee.Id, date, start, new TimeOnly(13, 30), "Demo vardiya; öğle arası 13:30–14:30."),
                EmployeeSchedule.Create(tenant.Id, employee.Id, date, new TimeOnly(14, 30), end, "Demo öğleden sonra vardiyası."));
        }
        var bookedService = services[0];
        // Three completed visits and two distinct future slots per employee; no overlapping reservations.
        for (var visit = 0; visit < 5; visit++)
        {
            var historic = visit < 3;
            var preferred = historic ? today.AddDays(-5 - staffIndex * 3 - visit * 6) : today.AddDays(2 + (visit - 3) * 3 + staffIndex);
            var date = historic ? days.Last(x => x <= preferred && x.DayOfWeek != DayOfWeek.Sunday) :
                days.First(x => x >= preferred && x.DayOfWeek != DayOfWeek.Sunday);
            var start = Utc(date, new TimeOnly(visit == 4 ? 15 : 11, 0));
            var end = start.AddMinutes(bookedService.DurationInMinutes!.Value);
            var created = historic ? start.AddDays(-2) : now;
            var reserved = end.AddMinutes(bookedService.BufferInMinutes!.Value);
            var appointmentWindow = Window(date.DayOfWeek, spec, staffIndex);
            var fits = (start >= Utc(date, appointmentWindow.Start) && reserved <= Utc(date, new TimeOnly(13, 30))) ||
                (start >= Utc(date, new TimeOnly(14, 30)) && reserved <= Utc(date, appointmentWindow.End));
            if (!fits) throw new InvalidOperationException("Demo booking does not fit its employee's working interval.");
            var appointmentCustomer = customers.OrderBy(x => x.Id == customers[(staffIndex + visit) % customers.Length].Id ? 0 : 1)
                .First(x => !customerVisits.TryGetValue(x.Id, out var visits) || !visits.Any(v => v.Start < reserved && v.End > start));
            if (!customerVisits.TryGetValue(appointmentCustomer.Id, out var customerBookings))
                customerVisits[appointmentCustomer.Id] = customerBookings = [];
            customerBookings.Add((start, reserved));
            var appointment = Appointment.Create(tenant.Id, appointmentCustomer.Id, employee.Id, bookedService.Id,
                start, end, reserved, bookedService.Price!.Value,
                "Demo ziyaret: tercihlerimi başlamadan önce görüşmek isterim.", created,
                historic ? start.AddHours(-12) : now.AddHours(12), Guid.CreateVersion7());
            if (historic || visit == 3)
                appointment.TransitionTo(AppointmentLifecycleAction.Approve, AppointmentActorType.BusinessOwner, owner.Id,
                    AppointmentStatusReason.Approved, null, historic ? created.AddHours(2) : now.AddTicks(1));
            if (historic)
            {
                appointment.TransitionTo(AppointmentLifecycleAction.CheckIn, AppointmentActorType.Employee, staffUser.Id,
                    AppointmentStatusReason.CheckedIn, null, start.AddMinutes(-5));
                appointment.TransitionTo(AppointmentLifecycleAction.StartService, AppointmentActorType.Employee, staffUser.Id,
                    AppointmentStatusReason.ServiceStarted, null, start);
                appointment.TransitionTo(AppointmentLifecycleAction.Complete, AppointmentActorType.Employee, staffUser.Id,
                    AppointmentStatusReason.ServiceCompleted, null, end);
                if (visit < 2)
                {
                    var rating = (staffIndex + visit + businessIndex) % 4 == 0 ? 4 : 5;
                    ratings.Add(rating);
                    appointment.Reviews.Add(new Review { TenantId = tenant.Id, AppointmentId = appointment.Id,
                        CustomerId = appointmentCustomer.Id, EmployeeId = employee.Id, Rating = rating,
                        Comment = comments[(staffIndex + visit + businessIndex) % comments.Length], CreatedAt = end.AddHours(3) });
                }
            }
            db.Appointments.Add(appointment);
        }
        var attendanceDate = days.Last(x => x < today);
        var shiftWindow = Window(attendanceDate.DayOfWeek, spec, staffIndex);
        var shift = AttendanceShift.Start(tenant.Id, employee.Id, Utc(attendanceDate, shiftWindow.Start));
        shift.CheckOut(Utc(attendanceDate, shiftWindow.End));
        db.AttendanceShifts.Add(shift);
        var leaveDate = days.First(x => x >= today.AddDays(12 + staffIndex));
        db.AvailabilityExceptions.Add(AvailabilityException.Create(tenant.Id, employee.Id, AvailabilityExceptionKind.Leave,
            Utc(leaveDate, new TimeOnly(0, 0)), Utc(leaveDate.AddDays(1), new TimeOnly(0, 0)), "Demo: planlı kişisel izin"));
        if (spec.Category is "barber" or "pet")
            db.EmployeeQueuePolicies.Add(EmployeeQueuePolicy.CreateDaily(tenant.Id, employee.Id, services[0].Id, spec.Category == "barber" ? 12 : 5));
        employeeManifest.Add(new { employeeId = employee.Id, userId = staffUser.Id, email = staffUser.Email,
            name = staffSpec.First + " " + staffSpec.Last, services = services.Select(s => new { s.Id, s.ServiceName, s.Price }) });
    }
    business.ReviewCount = ratings.Count;
    business.AverageRating = ratings.Average();
    foreach (var customer in customers.Take(2).Append(manualCustomer).Append(owner))
        db.CustomerBusinessBookmarks.Add(new CustomerBusinessBookmark { UserId = customer.Id, BusinessId = business.Id,
            IsFavorite = customer != manualCustomer || businessIndex is 0 or 1 or 5, ViewedAtUtc = now.AddMinutes(-businessIndex * 10) });
    var chat = Conversation.Create(tenant.Id, customers[0].Id);
    db.Conversations.Add(chat);
    var bodies = new[] { "Merhaba, ilk ziyaretimde hizmet seçeneklerini birlikte değerlendirebilir miyiz?", "Elbette. Randevudan önce beklentinizi ve bakım tercihlerinizi konuşabiliriz.", "Teşekkürler, belirtilen saatte geleceğim." };
    for (var index = 0; index < bodies.Length; index++)
    {
        var sent = now.AddHours(-4).AddMinutes(index * 12);
        chat.Messages.Add(ChatMessage.Create(tenant.Id, chat.Id, index == 1 ? owner.Id : customers[0].Id,
            Guid.CreateVersion7(), bodies[index], sent));
        chat.RecordMessage(sent);
    }
    manifest.Add(new { businessId = business.Id, tenantId = tenant.Id, spec.Name, spec.City, spec.District,
        ownerEmail = owner.Email, employees = employeeManifest });
    Console.WriteLine($"Prepared: {spec.Name} — {spec.City}/{spec.District}, 4 employees, 12 employee services.");
}
db.CustomerSavedSearches.Add(new CustomerSavedSearch { UserId = manualCustomer.Id, Name = "Giresun bakım seçenekleri",
    FiltersJson = JsonSerializer.Serialize(new BusinessSearchRequestDto { City = "Giresun" }) });
await db.SaveChangesAsync();
// Keep synthetic in-app history but never dispatch its generated real-time/push deliveries.
await db.NotificationOutbox.ExecuteDeleteAsync();
db.ChangeTracker.Clear();
var counts = new
{
    Businesses = await db.Businesses.CountAsync(), Employees = await db.Employees.IgnoreQueryFilters().CountAsync(),
    Services = await db.EmployeeServices.IgnoreQueryFilters().CountAsync(), Hours = await db.BusinessOpeningHours.CountAsync(),
    Media = await db.MarketplaceMedia.CountAsync(), Appointments = await db.Appointments.IgnoreQueryFilters().CountAsync(),
    Reviews = await db.Reviews.IgnoreQueryFilters().CountAsync(), Schedules = await db.EmployeeSchedules.IgnoreQueryFilters().CountAsync(),
    Users = await db.Users.CountAsync(), Templates = await db.WeeklyScheduleTemplates.IgnoreQueryFilters().CountAsync()
};
if (counts.Businesses != 8 || counts.Employees != 32 || counts.Services != 96 || counts.Hours != 56 ||
    counts.Media != 56 || counts.Appointments != 160 || counts.Reviews != 64 || counts.Templates != 32 ||
    await db.AccountEmailOutbox.AnyAsync() || await db.NotificationOutbox.AnyAsync())
    throw new InvalidOperationException("Seed consistency check failed; transaction will roll back.");
var credentials = new StringBuilder("# Ayarla — yerel demo giriş bilgileri\n\n");
credentials.AppendLine("Bu dosya Git dışında tutulur. Tüm kişiler kurgusaldır; .test adreslerine e-posta gitmez.");
credentials.AppendLine("Demo hesaplar e-posta doğrulanmış olarak oluşturuldu; bu gerçek e-posta teslim kanıtı değildir.");
credentials.AppendLine($"\nTüm demo hesaplar için parola: `{password}`\n");
credentials.AppendLine("Ana müşteri: `musteri@ayarla.test`. İşletme/çalışan hesabına girişten sonra ilgili oturumu seç.");
credentials.AppendLine("Eski hesaplar sıfırlamada silindi; tarayıcıda çıkış yap veya gizli pencere kullan.\n");
credentials.AppendLine("| Rol | İşletme | İsim | E-posta |\n| --- | --- | --- | --- |");
foreach (var account in accounts)
    credentials.AppendLine($"| {account.Role} | {account.Context} | {account.User.FirstName} {account.User.LastName} | {account.User.Email} |");
await File.WriteAllTextAsync(credentialPath, credentials.ToString(), new UTF8Encoding(false));
await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(new { generatedAtUtc = now, localDate = today,
    timeZone = "Europe/Istanbul", counts, businesses = manifest }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
await transaction.CommitAsync();
Console.WriteLine(JsonSerializer.Serialize(counts));
Console.WriteLine($"Seed committed. Local credentials: {credentialPath}. No email or push was sent; no server was started.");

MarketplaceMedia AddMedia(Business business, string kind, byte[] bytes, string contentType, Guid? employeeId = null)
{
    var media = new MarketplaceMedia { TenantId = business.TenantId, BusinessId = business.Id, EmployeeId = employeeId,
        Kind = kind, Content = bytes, ContentType = contentType };
    db.MarketplaceMedia.Add(media);
    return media;
}
static bool Works(DayOfWeek day, BusinessSpec spec, int staff) => spec.ClosedDay != day && (int)day != (staff + 2) % 7;
static (TimeOnly Start, TimeOnly End) Window(DayOfWeek day, BusinessSpec spec, int staff) =>
    (new TimeOnly(spec.Opens + staff % 2, 0), new TimeOnly((day == DayOfWeek.Sunday ? Math.Min(spec.Closes, 18) : spec.Closes) - staff % 2, 0));
static byte[] ReadPhoto(string path)
{
    if (!File.Exists(path)) throw new FileNotFoundException("Required demo photograph is missing.", path);
    using var bitmap = SKBitmap.Decode(path) ?? throw new InvalidOperationException("Invalid demo photograph.");
    if (bitmap.Width > 4096 || bitmap.Height > 4096 || (long)bitmap.Width * bitmap.Height > 12000000)
        throw new InvalidOperationException("Demo photograph exceeds supported dimensions.");
    using var image = SKImage.FromBitmap(bitmap);
    using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, 85) ?? throw new InvalidOperationException("Could not encode demo photograph.");
    if (encoded.Size > 2097152) throw new InvalidOperationException("Demo photograph exceeds media quota.");
    return encoded.ToArray();
}
static byte[] DrawBadge(string initials, string color)
{
    using var surface = SKSurface.Create(new SKImageInfo(512, 512));
    var canvas = surface.Canvas;
    canvas.Clear(SKColor.Parse(color));
    using var ring = new SKPaint { Color = new SKColor(255, 255, 255, 70), IsAntialias = true,
        Style = SKPaintStyle.Stroke, StrokeWidth = 4 };
    canvas.DrawRoundRect(new SKRect(30, 30, 482, 482), 70, 70, ring);
    using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true };
    using var typeface = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
    using var font = new SKFont(typeface, 175);
    var width = font.MeasureText(initials, out var bounds, paint);
    canvas.DrawText(initials, (512 - width) / 2, 256 - (bounds.Top + bounds.Bottom) / 2, SKTextAlign.Left, font, paint);
    using var image = surface.Snapshot();
    using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
    return encoded.ToArray();
}
internal sealed class NoTenant : ITenantService { public Guid? GetTenantId() => null; }
