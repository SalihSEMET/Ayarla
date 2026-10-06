using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Ayarla.Infrastructure.Persistence.Contexts;

public partial class AppDbContext
{
    public DbSet<EmployeeInvitation> EmployeeInvitations => Set<EmployeeInvitation>();
    public DbSet<ConsumedLocationProof> ConsumedLocationProofs => Set<ConsumedLocationProof>();
    public DbSet<ModerationReport> ModerationReports => Set<ModerationReport>();
    public DbSet<UserBlock> UserBlocks => Set<UserBlock>();

    private static void ConfigureTrustOperationsModel(ModelBuilder model)
    {
        var invitation = model.Entity<EmployeeInvitation>();
        invitation.ToTable("EmployeeInvitations", "dbo", t => {
            t.HasCheckConstraint("CK_EmployeeInvitations_State", "([Status] = 'Pending' AND [ConsumedAtUtc] IS NULL) OR ([Status] IN ('Accepted','Rejected','Cancelled','Expired') AND [ConsumedAtUtc] IS NOT NULL)");
            t.HasCheckConstraint("CK_EmployeeInvitations_Lifetime", "[ExpiresAtUtc] > [CreatedAt]");
        });
        invitation.Property(x => x.Title).HasMaxLength(150);
        invitation.Property(x => x.TokenHash).HasMaxLength(64);
        invitation.Property(x => x.Status).HasMaxLength(20);
        invitation.Property(x => x.RowVersion).IsRowVersion();
        invitation.HasIndex(x => x.TokenHash).IsUnique();
        invitation.HasIndex(x => new { x.TenantId, x.RecipientId }).IsUnique().HasFilter("[Status] = 'Pending'");
        invitation.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RecipientId);
        invitation.HasOne<AppUser>().WithMany().HasForeignKey(x => x.InviterId);
        invitation.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId);
        var proof = model.Entity<ConsumedLocationProof>();
        proof.ToTable("ConsumedLocationProofs", "dbo");
        proof.Property(x => x.TokenHash).HasMaxLength(64);
        proof.HasIndex(x => x.TokenHash).IsUnique();
        proof.HasIndex(x => x.Nonce).IsUnique();
        proof.HasIndex(x => x.ApplicationId).IsUnique();
        proof.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId);
        proof.HasOne<AppUser>().WithMany().HasForeignKey(x => x.OwnerId);
        var report = model.Entity<ModerationReport>();
        report.ToTable("ModerationReports", "dbo", t => {
            t.HasCheckConstraint("CK_ModerationReports_Target", "[TargetKind] IN ('User','Review','ChatMessage')");
            t.HasCheckConstraint("CK_ModerationReports_Status", "[Status] IN ('Open','Resolved','Appealed','Closed')");
        });
        report.Property(x => x.TargetKind).HasMaxLength(20);
        report.Property(x => x.Reason).HasMaxLength(1000);
        report.Property(x => x.Status).HasMaxLength(20);
        report.Property(x => x.Decision).HasMaxLength(30);
        report.Property(x => x.DecisionReason).HasMaxLength(1000);
        report.Property(x => x.AppealReason).HasMaxLength(1000);
        report.Property(x => x.AppealDecisionReason).HasMaxLength(1000);
        report.Property(x => x.AppealDecision).HasMaxLength(30);
        report.Property(x => x.RowVersion).IsRowVersion();
        report.HasIndex(x => new { x.ReporterId, x.TargetKind, x.TargetId }).IsUnique();
        report.HasIndex(x => new { x.Status, x.CreatedAt });
        report.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ReporterId);
        var block = model.Entity<UserBlock>();
        block.ToTable("UserBlocks", "dbo");
        block.Property(x => x.Reason).HasMaxLength(1000);
        block.HasIndex(x => new { x.BlockerId, x.BlockedId }).IsUnique();
        block.HasOne<AppUser>().WithMany().HasForeignKey(x => x.BlockerId);
        block.HasOne<AppUser>().WithMany().HasForeignKey(x => x.BlockedId);
        var business = model.Entity<Business>();
        business.Property(x => x.VerificationStatus).HasDefaultValue(BusinessVerificationStatus.PendingVerification);
        business.ToTable("Businesses", "dbo", t => t.HasCheckConstraint("CK_Businesses_VerificationStatus", "[VerificationStatus] IN (1,2,3,4)"));
        business.Property(x => x.VerificationReason).HasMaxLength(1000);
        business.Property(x => x.VerificationEvidence).HasMaxLength(1000);
        business.Property(x => x.VerificationAppeal).HasMaxLength(1000);
        business.Property(x => x.TrustRowVersion).IsRowVersion();
        business.HasIndex(x => new { x.VerificationStatus, x.CreatedAt });
        var utc = new ValueConverter<DateTime, DateTime>(value => value,
            value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        foreach (var type in new[] { typeof(EmployeeInvitation), typeof(ConsumedLocationProof),
                     typeof(ModerationReport), typeof(UserBlock), typeof(Business) })
            foreach (var property in model.Model.FindEntityType(type)!.GetProperties()
                         .Where(x => x.ClrType == typeof(DateTime) || x.ClrType == typeof(DateTime?)))
                property.SetValueConverter(utc);
    }
}
