using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vyapar.Domain.Entities.Background;
using Vyapar.Domain.Entities.Notifications;
using Vyapar.Domain.Entities.Shops;
using Vyapar.Domain.Entities.Tenants;
using Vyapar.Domain.Entities.Users;

namespace Vyapar.Infrastructure.Persistence.Configurations.Notifications;

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications", t => t.HasCheckConstraint("ck_notifications_category", Categories()));
        builder.HasKey(x => x.NotificationId);
        builder.Property(x => x.Category).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Body).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.Link).HasMaxLength(300);
        builder.Property(x => x.SourceKey).HasMaxLength(200).IsRequired();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Shop>().WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.RecipientUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.RecipientUserId, x.SourceKey }).IsUnique().HasDatabaseName("ux_notifications_source");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.RecipientUserId, x.CreatedAt }).HasDatabaseName("ix_notifications_inbox");
        builder.HasIndex(x => new { x.TenantId, x.RecipientUserId }).HasFilter("read_at IS NULL").HasDatabaseName("ix_notifications_unread");
        builder.HasIndex(x => new { x.TenantId, x.SourceKey }).HasFilter("pushed_at IS NULL").HasDatabaseName("ix_notifications_push_pending");
    }

    internal static string Categories() =>
        "category IN (" + string.Join(", ", NotificationCategories.All.Select(c => $"'{c}'")) + ")";
}

public sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        builder.ToTable("notification_preferences", t => t.HasCheckConstraint("ck_notification_preferences_category", NotificationConfiguration.Categories()));
        builder.HasKey(x => x.NotificationPreferenceId);
        builder.Property(x => x.Category).HasMaxLength(50).IsRequired();
        builder.Property(x => x.PushEnabled).HasDefaultValue(true);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Shop>().WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.Category }).IsUnique().HasDatabaseName("ux_notification_preferences_category");
    }
}

public sealed class EmailMessageConfiguration : IEntityTypeConfiguration<EmailMessage>
{
    public void Configure(EntityTypeBuilder<EmailMessage> builder)
    {
        builder.ToTable("email_messages", t =>
        {
            t.HasCheckConstraint("ck_email_messages_status", "status IN ('pending', 'sent', 'failed')");
            t.HasCheckConstraint("ck_email_messages_category", NotificationConfiguration.Categories());
        });
        builder.HasKey(x => x.EmailMessageId);
        builder.Property(x => x.Category).HasMaxLength(50).IsRequired();
        builder.Property(x => x.RecipientEmail).HasMaxLength(254).IsRequired();
        builder.Property(x => x.Subject).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Body).HasMaxLength(10000).IsRequired();
        builder.Property(x => x.SourceKey).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.LastError).HasMaxLength(2000);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Shop>().WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.SourceKey, x.RecipientEmail }).IsUnique().HasDatabaseName("ux_email_messages_source");
        builder.HasIndex(x => new { x.TenantId, x.Status, x.CreatedAt }).HasDatabaseName("ix_email_messages_status");
    }
}

public sealed class ScheduledJobRunConfiguration : IEntityTypeConfiguration<ScheduledJobRun>
{
    public void Configure(EntityTypeBuilder<ScheduledJobRun> builder)
    {
        builder.ToTable("scheduled_job_runs", t => t.HasCheckConstraint("ck_scheduled_job_runs_status", "status IN ('running', 'succeeded', 'failed')"));
        builder.HasKey(x => x.ScheduledJobRunId);
        builder.Property(x => x.JobName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.RunKey).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.WorkerId).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Error).HasMaxLength(2000);
        builder.HasIndex(x => new { x.JobName, x.RunKey }).IsUnique().HasDatabaseName("ux_scheduled_job_runs_period");
        builder.HasIndex(x => new { x.JobName, x.StartedAt }).HasDatabaseName("ix_scheduled_job_runs_recent");
    }
}

public sealed class WorkerInstanceConfiguration : IEntityTypeConfiguration<WorkerInstance>
{
    public void Configure(EntityTypeBuilder<WorkerInstance> builder)
    {
        builder.ToTable("worker_instances");
        builder.HasKey(x => x.WorkerId);
        builder.Property(x => x.WorkerId).HasMaxLength(100);
        builder.Property(x => x.HostName).HasMaxLength(200).IsRequired();
    }
}

/// <summary>Push tokens are per browser, not per business, so this table has no row-level security; every query filters by user.</summary>
public sealed class PushSubscriptionConfiguration : IEntityTypeConfiguration<PushSubscription>
{
    public void Configure(EntityTypeBuilder<PushSubscription> builder)
    {
        builder.ToTable("push_subscriptions");
        builder.HasKey(x => x.Token);
        builder.Property(x => x.Token).HasMaxLength(500);
        builder.Property(x => x.UserAgent).HasMaxLength(300);
        builder.Property(x => x.Language).HasMaxLength(10);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.TenantId, x.UserId }).HasDatabaseName("ix_push_subscriptions_user");
    }
}
