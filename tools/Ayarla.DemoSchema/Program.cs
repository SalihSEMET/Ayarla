using System.Text;
using Ayarla.Application.Interfaces;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Ayarla.Infrastructure.Demo;
using Microsoft.EntityFrameworkCore.Infrastructure;
using System.Globalization;

// GENERATE ONLY. Never opens a SQL connection, migrates, seeds, imports or starts
// a host. An administrator applies the reviewed SQL to a separate cloud copy.
if (args.Length != 2 || !DateOnly.TryParseExact(args[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var baselineDate))
    throw new ArgumentException("Pass a new output .sql path under artifacts/demo-schema and the fixture's local date (yyyy-MM-dd).");
var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
while (!File.Exists(Path.Combine(root, "Ayarla.slnx")))
    root = Directory.GetParent(root)?.FullName ?? throw new InvalidOperationException("Repository required.");
var target = Path.GetFullPath(args[0]);
var allowed = Path.Combine(root, "artifacts", "demo-schema") + Path.DirectorySeparatorChar;
if (!target.StartsWith(allowed, StringComparison.OrdinalIgnoreCase) || Path.GetExtension(target) != ".sql" || File.Exists(target))
    throw new InvalidOperationException("Generate into a NEW .sql file under artifacts/demo-schema only.");
using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
    .UseSqlServer("Server=unused;Database=AyarlaPortfolio;Integrated Security=True", sql => sql.UseNetTopologySuite()).Options, new NoTenant());
var entities = db.Model.GetEntityTypes().Where(e => e.GetTableName() is not null && e.FindPrimaryKey() is not null).ToArray();
if (entities.Any(e => e.GetSchema() is not ("dbo" or "ops") || e.FindPrimaryKey()!.Properties.Count != 1 || e.FindProperty("Id")?.ClrType != typeof(Guid)))
    throw new InvalidOperationException("Review clone logic for new schemas or non-GUID primary keys.");
var ordered = new List<IEntityType>();
var remaining = entities.ToList();
while (remaining.Count > 0)
{
    var ready = remaining.Where(e => e.GetForeignKeys().All(f => f.PrincipalEntityType == e || ordered.Contains(f.PrincipalEntityType))).ToArray();
    if (ready.Length == 0) throw new InvalidOperationException("Cyclic aggregate dependency requires an explicit clone plan.");
    ordered.AddRange(ready); remaining.RemoveAll(ready.Contains);
}
string Q(string value) => "[" + value.Replace("]", "]]") + "]";
string Destination(IEntityType e) => "[__SLOT___" + e.GetSchema() + "]." + Q(e.GetTableName()!);
var ddl = db.Database.GenerateCreateScript();
var mediaHeader = "CREATE TABLE [dbo].[MarketplaceMedia] (";
if (!ddl.Contains(mediaHeader, StringComparison.Ordinal)) throw new InvalidOperationException("Media DDL format changed.");
ddl = ddl.Replace(mediaHeader, mediaHeader + "\n    [BaselineContentId] uniqueidentifier NULL,", StringComparison.Ordinal)
    .Replace("DATALENGTH([Content]) BETWEEN 1 AND 2097152", "(DATALENGTH([Content]) BETWEEN 1 AND 2097152 AND [BaselineContentId] IS NULL) OR (DATALENGTH([Content]) = 0 AND [BaselineContentId] IS NOT NULL)", StringComparison.Ordinal)
    .Replace("[dbo]", "[__SLOT___dbo]", StringComparison.Ordinal).Replace("[ops]", "[__SLOT___ops]", StringComparison.Ordinal)
    .Replace("N'dbo'", "N'__SLOT___dbo'", StringComparison.Ordinal).Replace("N'ops'", "N'__SLOT___ops'", StringComparison.Ordinal);
// DDL batches must stay separate (e.g. CREATE FUNCTION is first in its batch).
var creation = new StringBuilder("EXEC(N'CREATE SCHEMA [__SLOT___dbo] AUTHORIZATION [dbo];');\nEXEC(N'CREATE SCHEMA [__SLOT___ops] AUTHORIZATION [dbo];');\n");
// Rebase only CLONES by whole weeks: weekdays, opening hours and relative
// chronology stay aligned. The immutable imported baseline is never updated.
creation.AppendLine($"DECLARE @days int=DATEDIFF(day,CONVERT(date,'{baselineDate:yyyy-MM-dd}',23),CONVERT(date,SYSDATETIMEOFFSET() AT TIME ZONE N'Turkey Standard Time'))/7*7; IF @days<0 SET @days=0;");
foreach (var batch in System.Text.RegularExpressions.Regex.Split(ddl, @"(?m)^GO\s*\r?$"))
    if (!string.IsNullOrWhiteSpace(batch)) creation.AppendLine("EXEC(N'" + batch.Replace("'", "''") + "');");
var excluded = new HashSet<string>(StringComparer.Ordinal) {
    "AuthSessions", "RevokedSessionFamilies", "AccountSecurityTokens", "AccountEmailOutbox",
    "AccountEmailDeliveryStates", "AccountEmailDeliveryAttempts", "DevicePushTokens", "ConsumedLocationProofs",
    "NotificationOutbox", "NotificationPushReceipts", "AppointmentReminders", "SlotWaitlistEntries" };
foreach (var entity in ordered)
{
    var store = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
    // Rowversion regenerates; other concurrency tokens (e.g. revisions) are data.
    var properties = entity.GetProperties().Where(p => p.GetComputedColumnSql() is null && p.GetColumnType() is not ("rowversion" or "timestamp") &&
        !(p.ClrType == typeof(byte[]) && p.ValueGenerated == ValueGenerated.OnAddOrUpdate))
        .ToArray();
    var columns = properties.Select(p => p.GetColumnName(store)!).ToArray();
    if (!excluded.Contains(entity.GetTableName()!))
    {
        var selections = properties.Select(p => {
            var column = Q(p.GetColumnName(store)!);
            if (entity.GetTableName() == "MarketplaceMedia" && p.Name == "Content") return "CONVERT(varbinary(max),0x)";
            // Existing invitation rows remain visible, but their baseline email
            // secrets must not be reusable in another visitor's copied inbox.
            if (entity.GetTableName() == "EmployeeInvitations" && p.Name == "TokenHash")
                return "CONVERT(varchar(64),HASHBYTES('SHA2_256',CRYPT_GEN_RANDOM(32)),2)";
            var type = Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType;
            return type == typeof(DateTime) || type == typeof(DateOnly) ? $"DATEADD(day,@days,{column})" : column;
        });
        var names = string.Join(",", columns.Select(Q));
        var values = string.Join(",", selections);
        if (entity.GetTableName() == "MarketplaceMedia") { names += ",[BaselineContentId]"; values += ",[Id]"; }
        creation.AppendLine($"INSERT INTO {Destination(entity)} ({names}) SELECT {values} FROM {Q(entity.GetSchema()!)}.{Q(entity.GetTableName()!)};");
    }
    creation.AppendLine($"ALTER TABLE {Destination(entity)} ADD [VisitSlot] int NOT NULL DEFAULT(__SLOT_NUMBER__) CHECK ([VisitSlot]=__SLOT_NUMBER__);");
}
// A foreign key makes shared immutable bytes a reference, not duplicated data.
creation.AppendLine("ALTER TABLE [__SLOT___dbo].[MarketplaceMedia] ADD CONSTRAINT [FK_DemoMedia_Blob] FOREIGN KEY ([BaselineContentId]) REFERENCES [demo].[MediaBlobs]([Id]);");
creation.AppendLine("DECLARE @fn nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'ops.DiscoveryOpenAt')); IF @fn IS NULL THROW 51002,'Discovery function missing',1;");
creation.AppendLine("SET @fn=REPLACE(REPLACE(REPLACE(REPLACE(@fn,N'[dbo]',N'[__SLOT___dbo]'),N'[ops]',N'[__SLOT___ops]'),N'dbo.',N'__SLOT___dbo.'),N'ops.',N'__SLOT___ops.'); EXEC sys.sp_executesql @fn;");
foreach (var entity in ordered)
{
    // Bind policies only after the nested schema/table DDL has executed. SQL
    // binds the policy's schema during batch compilation, before those EXECs.
    var policy = $"CREATE SECURITY POLICY [__SLOT___{entity.GetSchema()}].[RLS_{entity.GetTableName()}] ADD FILTER PREDICATE [demo].[AllowSlot]([VisitSlot]) ON {Destination(entity)}, ADD BLOCK PREDICATE [demo].[AllowSlot]([VisitSlot]) ON {Destination(entity)} AFTER INSERT, ADD BLOCK PREDICATE [demo].[AllowSlot]([VisitSlot]) ON {Destination(entity)} AFTER UPDATE WITH (STATE=ON, SCHEMABINDING=ON);";
    creation.AppendLine("EXEC(N'" + policy.Replace("'", "''") + "');");
    var name = entity.GetTableName()!;
    var quota = $"CREATE TRIGGER [__SLOT___{entity.GetSchema()}].[Quota_{name}] ON {Destination(entity)} AFTER INSERT,UPDATE AS BEGIN SET NOCOUNT ON; " +
        $"DECLARE @lock int; EXEC @lock=sys.sp_getapplock @Resource=N'Ayarla.Demo.__SLOT__.Quota',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=5000; " +
        $"IF @lock<0 THROW 51003,'Demo write capacity busy',1; IF (SELECT COUNT_BIG(*) FROM {Destination(entity)} WITH (UPDLOCK,HOLDLOCK))>__ROW_LIMIT__ THROW 51003,'Demo row quota reached; start a new visit',1; " +
        (name == "MarketplaceMedia" ? $"IF (SELECT COALESCE(SUM(CONVERT(bigint,DATALENGTH([Content]))),0) FROM {Destination(entity)} WITH (UPDLOCK,HOLDLOCK))>8388608 THROW 51003,'Demo upload quota is 8 MiB per visit',1; " : "") + "END;";
    creation.AppendLine($"DECLARE @limit_{name} bigint=(SELECT COUNT_BIG(*) FROM {Q(entity.GetSchema()!)}.{Q(name)})+500; DECLARE @trigger_{name} nvarchar(max)=REPLACE(N'{quota.Replace("'", "''")}',N'__ROW_LIMIT__',CONVERT(nvarchar(20),@limit_{name})); EXEC sys.sp_executesql @trigger_{name};");
}
creation.AppendLine("EXEC(N'GRANT SELECT,INSERT,UPDATE,DELETE,EXECUTE ON SCHEMA::[__SLOT___dbo] TO [ayarla_demo_runtime]; GRANT SELECT,INSERT,UPDATE,DELETE,EXECUTE ON SCHEMA::[__SLOT___ops] TO [ayarla_demo_runtime];');");
var cleanup = new StringBuilder("DROP FUNCTION [__SLOT___ops].[DiscoveryOpenAt];\n");
foreach (var entity in ordered.AsEnumerable().Reverse())
    cleanup.AppendLine($"DROP SECURITY POLICY [__SLOT___{entity.GetSchema()}].[RLS_{entity.GetTableName()}]; DROP TABLE {Destination(entity)};");
cleanup.AppendLine("DROP SCHEMA [__SLOT___ops]; DROP SCHEMA [__SLOT___dbo];");
var template = File.ReadAllText(Path.Combine(root, "tools", "Ayarla.DemoSchema", "control-plane.sql"));
template = template.Replace("/*POOL_CONTROL*/", File.ReadAllText(Path.Combine(root, "tools", "Ayarla.DemoSchema", "pool-control-plane.sql"))
    .Replace("/*BASELINE_DATE*/", baselineDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), StringComparison.Ordinal);
template = template.Replace("/*VISIT_LIFECYCLE*/", File.ReadAllText(Path.Combine(root, "tools", "Ayarla.DemoSchema", "visit-lifecycle.sql")), StringComparison.Ordinal);
var result = template.Replace("/*CREATE_TEMPLATE*/", creation.ToString().Replace("'", "''"), StringComparison.Ordinal)
    .Replace("/*CLEANUP_TEMPLATE*/", cleanup.ToString().Replace("'", "''"), StringComparison.Ordinal);
// Repeat the database guard for EVERY batch. Clients such as SSMS may continue
// after an earlier THROW; CREATE FUNCTION/PROCEDURE still run first inside EXEC.
result = string.Join("\nGO\n", System.Text.RegularExpressions.Regex.Split(result, @"(?m)^GO\s*\r?$")
    .Where(batch => !string.IsNullOrWhiteSpace(batch)).Select(batch =>
        "IF DB_NAME() NOT LIKE N'%Portfolio' OR DB_NAME()=N'Ayarla' THROW 51000,'Separate Portfolio database required.',1;\nEXEC(N'" +
        batch.Replace("'", "''") + "');"));
// Static model/SQL compilation only; these contexts never open connections.
foreach (var slot in Enumerable.Range(1, DemoSchema.MaximumSlots))
{
    using var preview = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlServer("Server=unused;Database=AyarlaPortfolio;Integrated Security=True", sql => sql.UseNetTopologySuite())
        .ReplaceService<IModelCacheKeyFactory, DemoModelCacheKeyFactory>().Options, new NoTenant(), new PreviewWorkspace(slot));
    foreach (var original in entities)
    {
        var mapped = preview.Model.FindEntityType(original.ClrType)!;
        if (mapped.GetSchema() != DemoSchema.For(slot, original.GetSchema()!) || mapped.GetTableName() != original.GetTableName())
            throw new InvalidOperationException("Aggregate mapping did not stay inside its demo slot.");
    }
    var query = preview.Users.IgnoreQueryFilters().ToQueryString();
    if (!query.Contains($"[{DemoSchema.For(slot, "dbo")}].[Users]", StringComparison.Ordinal))
        throw new InvalidOperationException("User SQL mapping changed.");
}
Directory.CreateDirectory(Path.GetDirectoryName(target)!);
File.WriteAllText(target, result, new UTF8Encoding(false));
Console.WriteLine($"Generated only: {entities.Length} aggregate tables; 8 slots; baseline SQL access was NOT performed.");
Console.WriteLine(target);

sealed class NoTenant : ITenantService { public Guid? GetTenantId() => null; }
sealed class PreviewWorkspace(int slot) : IDemoWorkspace
{
    public bool Enabled => true;
    public Guid? Id => Guid.Empty;
    public int? Slot => slot;
    public DateTime? ExpiresAtUtc => DateTime.MaxValue;
}
