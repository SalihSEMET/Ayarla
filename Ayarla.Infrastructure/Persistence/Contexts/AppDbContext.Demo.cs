using Ayarla.Domain.Entities.Shared;
using Ayarla.Infrastructure.Demo;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Persistence.Contexts;

public sealed class DemoMediaBlob
{
    public Guid Id { get; set; }
    public byte[] Content { get; set; } = [];
}

public partial class AppDbContext
{
    // SignalR method scopes cannot depend on an ambient HTTP context. Bind the
    // already validated hub principal explicitly before any database operation.
    public void BindDemoTenant(Guid? tenantId)
    {
        if (DemoWorkspace?.Enabled != true || DemoWorkspace.Id is null)
            throw new InvalidOperationException("Validated demo workspace required.");
        if (_demoTenantBound && _tenantId != tenantId)
            throw new InvalidOperationException("A hub scope cannot change tenant.");
        _tenantId = tenantId;
        _demoTenantBound = true;
    }

    public string QualifiedTable(string schema, string table) => DemoSchema.Qualify(DemoWorkspace, schema, table);
    public DbSet<DemoMediaBlob> DemoMediaBlobs => Set<DemoMediaBlob>();

    private void ConfigureDemoModel(ModelBuilder model)
    {
        if (DemoWorkspace?.Enabled != true) { model.Ignore<DemoMediaBlob>(); return; }
        var slot = DemoWorkspace.Slot ?? throw new InvalidOperationException("Demo workspace required before constructing a context.");
        foreach (var entity in model.Model.GetEntityTypes())
        {
            if (entity.GetTableName() is not null)
            {
                entity.SetSchema(DemoSchema.For(slot, entity.GetSchema() ?? "dbo"));
                // SQL quota triggers require EF's trigger-compatible write SQL.
                entity.UseSqlOutputClause(false);
            }
        }
        model.HasDefaultSchema(DemoSchema.For(slot, "dbo"));
        model.HasDbFunction(typeof(AppDbContext).GetMethod(nameof(DiscoveryOpenAt))!)
            .HasSchema(DemoSchema.For(slot, "ops"));
        model.Entity<MarketplaceMedia>().Property<Guid?>("BaselineContentId");
        model.Entity<MarketplaceMedia>().ToTable("MarketplaceMedia", DemoSchema.For(slot, "dbo"), t =>
            t.HasCheckConstraint("CK_MarketplaceMedia_Size", "(DATALENGTH([Content]) BETWEEN 1 AND 2097152 AND [BaselineContentId] IS NULL) OR (DATALENGTH([Content]) = 0 AND [BaselineContentId] IS NOT NULL)"));
        model.Entity<DemoMediaBlob>().ToTable("MediaBlobs", "demo");
        model.Entity<DemoMediaBlob>().HasKey(x => x.Id);
        // Byte-store writes are denied in SQL too. It is not a clonable aggregate.
    }
}
