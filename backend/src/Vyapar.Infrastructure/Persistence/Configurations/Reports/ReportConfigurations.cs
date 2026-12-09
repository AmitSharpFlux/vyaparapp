using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vyapar.Domain.Entities.Reports;
using Vyapar.Domain.Entities.Shops;
using Vyapar.Domain.Entities.Tenants;
using Vyapar.Domain.Entities.Users;

namespace Vyapar.Infrastructure.Persistence.Configurations.Reports;

public sealed class ReportExportConfiguration : IEntityTypeConfiguration<ReportExport>
{
    public void Configure(EntityTypeBuilder<ReportExport> builder)
    {
        builder.ToTable("report_exports", t =>
        {
            t.HasCheckConstraint("ck_report_exports_format", "format IN ('csv','xlsx','pdf')");
            t.HasCheckConstraint("ck_report_exports_status", "status IN ('queued','processing','completed','failed','expired')");
        });
        builder.HasKey(x => x.ReportExportId);
        builder.Property(x => x.ReportKey).HasMaxLength(100).IsRequired();
        builder.Property(x => x.ReportTitle).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Format).HasMaxLength(10).IsRequired();
        builder.Property(x => x.ParametersJson).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.FileName).HasMaxLength(255);
        builder.Property(x => x.StorageKey).HasMaxLength(500);
        builder.Property(x => x.ContentType).HasMaxLength(150);
        builder.Property(x => x.Error).HasMaxLength(2000);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Shop>().WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.RequestedByUserId, x.RequestedAt }).HasDatabaseName("ix_report_exports_requester");
    }
}
