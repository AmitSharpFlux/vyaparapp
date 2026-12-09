using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using Vyapar.Application.Caching;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Customers;
using Vyapar.Application.Products;
using Vyapar.Application.Pricing;
using Vyapar.Application.Gst;
using Vyapar.Application.Orders;
using Vyapar.Application.Billing;
using Vyapar.Infrastructure.Pdf;
using Vyapar.Infrastructure.Persistence.Repositories.Billing;
using Vyapar.Infrastructure.Persistence.Repositories.Pricing;
using Vyapar.Infrastructure.Persistence.Repositories.Products;
using Vyapar.Application.Shops;
using Vyapar.Application.Spreadsheets;
using Vyapar.Application.Storage;
using Vyapar.Infrastructure.Persistence.Interceptors;
using Vyapar.Infrastructure.Caching;
using Vyapar.Infrastructure.Configuration;
using Vyapar.Infrastructure.HealthChecks;
using Vyapar.Infrastructure.Persistence;
using Vyapar.Infrastructure.Persistence.Repositories.Customers;
using Vyapar.Infrastructure.Persistence.Repositories.Shops;
using Vyapar.Infrastructure.Persistence.Repositories.Gst;
using Vyapar.Infrastructure.Persistence.Repositories.Orders;
using Vyapar.Infrastructure.Spreadsheets;
using Vyapar.Infrastructure.Storage;

namespace Vyapar.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddVyaparInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("VyaparDatabase")
            ?? throw new InvalidOperationException("Connection string 'VyaparDatabase' is not configured.");

        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantContextInitializer>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<TenantTransactionInterceptor>();
        services.AddScoped<Caching.CacheInvalidationInterceptor>();
        services.AddScoped<Outbox.OutboxEventInterceptor>();

        services.AddDbContext<VyaparDbContext>((sp, options) =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(VyaparDbContext).Assembly.FullName))
                .AddInterceptors(
                    sp.GetRequiredService<TenantTransactionInterceptor>(),
                    sp.GetRequiredService<Caching.CacheInvalidationInterceptor>(),
                    sp.GetRequiredService<Outbox.OutboxEventInterceptor>()));

        services.AddScoped<IShopRepository, ShopRepository>();
        services.AddScoped<IGstRepository, GstRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IProductCategoryRepository, ProductCategoryRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IProductAttributeRepository, ProductAttributeRepository>();
        services.AddScoped<IUnitRepository, UnitRepository>();
        services.AddScoped<IProductVariantRepository, ProductVariantRepository>();
        services.AddScoped<IProductPackagingRepository, ProductPackagingRepository>();
        services.AddScoped<IProductSkuRepository, ProductSkuRepository>();
        services.AddScoped<IPricingRepository, PricingRepository>();
        services.AddScoped<ICustomerPricingRepository, CustomerPricingRepository>();
        services.AddScoped<IBillingRepository, BillingRepository>();
        services.AddScoped<Vyapar.Application.Returns.ISalesReturnRepository, Persistence.Repositories.Returns.SalesReturnRepository>();
        services.AddScoped<Vyapar.Application.Inventory.IInventoryRepository, Persistence.Repositories.Inventory.InventoryRepository>();
        services.AddScoped<Vyapar.Application.Inventory.IOutboxStore, Persistence.Repositories.Inventory.OutboxStore>();
        services.AddOptions<InvoicePdfOptions>().Bind(configuration.GetSection(InvoicePdfOptions.SectionName));
        services.AddSingleton<IInvoicePdfRenderer, QuestInvoicePdfRenderer>();
        services.AddSingleton<ITabularFileService, TabularFileService>();

        services.AddOptions<FileStorageOptions>()
            .Bind(configuration.GetSection(FileStorageOptions.SectionName))
            .Validate(options => options.IsValid, "FileStorage:Provider must be 'Local', or 'S3' with FileStorage:S3:BucketName (and both keys or neither)")
            .ValidateOnStart();
        var storageProvider = configuration[$"{FileStorageOptions.SectionName}:Provider"];
        if (string.Equals(storageProvider, "S3", StringComparison.OrdinalIgnoreCase))
            services.AddSingleton<IFileStorageService, S3FileStorageService>();
        else
            services.AddSingleton<IFileStorageService, LocalFileStorageService>();

        services.AddOptions<RedisOptions>()
            .Bind(configuration.GetSection(RedisOptions.SectionName))
            .Validate(options => !string.IsNullOrWhiteSpace(options.Configuration), "Redis configuration is required")
            .ValidateOnStart();

        services.AddStackExchangeRedisCache(options =>
        {
            var redisOptions = configuration
                .GetSection(RedisOptions.SectionName)
                .Get<RedisOptions>() ?? new RedisOptions();

            var redisConfiguration = ConfigurationOptions.Parse(redisOptions.Configuration);
            redisConfiguration.AbortOnConnectFail = false;
            redisConfiguration.ConnectTimeout = 1500;
            redisConfiguration.SyncTimeout = 1500;

            options.ConfigurationOptions = redisConfiguration;
            options.InstanceName = redisOptions.InstanceName;
        });

        services.AddOptions<CachingOptions>().Bind(configuration.GetSection(CachingOptions.SectionName));
        services.AddSingleton<CacheAvailability>();
        services.AddScoped<ICacheService, RedisCacheService>();
        services.AddScoped<Caching.TenantCacheVersions>();
        services.AddScoped<ITenantCache, Caching.TenantCache>();

        // Background processing: the PostgreSQL outbox is the source of truth; Redis only wakes the worker sooner.
        services.AddOptions<OutboxOptions>().Bind(configuration.GetSection(OutboxOptions.SectionName));
        services.AddSingleton<WorkerIdentity>();
        services.AddSingleton<Outbox.RedisConnectionProvider>();
        services.AddSingleton<Vyapar.Application.Inventory.IOutboxSignal, Outbox.RedisOutboxSignal>();
        services.AddScoped<Outbox.OutboxDispatcher>();

        services.AddOptions<EmailOptions>().Bind(configuration.GetSection(EmailOptions.SectionName))
            .Validate(o => o.Provider is "Log" or "Smtp", "Email:Provider must be 'Log' or 'Smtp'")
            .Validate(o => o.Provider != "Smtp" || !string.IsNullOrWhiteSpace(o.Smtp.Host), "Email:Smtp:Host is required for the Smtp provider");
        if (string.Equals(configuration[$"{EmailOptions.SectionName}:Provider"], "Smtp", StringComparison.OrdinalIgnoreCase))
            services.AddSingleton<Vyapar.Application.Notifications.IEmailSender, Notifications.SmtpEmailSender>();
        else
            services.AddSingleton<Vyapar.Application.Notifications.IEmailSender, Notifications.LoggingEmailSender>();
        services.AddScoped<Vyapar.Application.Notifications.INotificationService, Notifications.NotificationService>();
        services.AddScoped<Vyapar.Application.Notifications.IEmailDeliveryService, Notifications.EmailDeliveryService>();
        services.AddOptions<PushOptions>().Bind(configuration.GetSection(PushOptions.SectionName))
            .Validate(o => o.Provider is "None" or "Log" or "Fcm", "Push:Provider must be 'None', 'Log' or 'Fcm'")
            .Validate(o => !o.IsFcm || !string.IsNullOrWhiteSpace(o.Fcm.ProjectId), "Push:Fcm:ProjectId is required for the Fcm provider");
        var pushProvider = configuration[$"{PushOptions.SectionName}:Provider"];
        if (string.Equals(pushProvider, "Fcm", StringComparison.OrdinalIgnoreCase))
            services.AddSingleton<Vyapar.Application.Notifications.IPushSender, Notifications.FcmPushSender>();
        else if (string.Equals(pushProvider, "Log", StringComparison.OrdinalIgnoreCase))
            services.AddSingleton<Vyapar.Application.Notifications.IPushSender, Notifications.LoggingPushSender>();
        else
            services.AddSingleton<Vyapar.Application.Notifications.IPushSender, Notifications.DisabledPushSender>();
        services.AddScoped<Vyapar.Application.Notifications.IPushDeliveryService, Notifications.PushDeliveryService>();
        services.AddSingleton<Notifications.TenantWorkRunner>();

        services.AddOptions<ScheduleOptions>().Bind(configuration.GetSection(ScheduleOptions.SectionName));
        services.AddOptions<RetentionOptions>().Bind(configuration.GetSection(RetentionOptions.SectionName));
        services.AddOptions<ReminderOptions>().Bind(configuration.GetSection(ReminderOptions.SectionName));
        services.AddScoped<Background.BackgroundStore>();
        services.AddSingleton<Background.TempFileCleanupJob>();
        services.AddSingleton<Background.IScheduledJob, Background.PaymentReminderJob>();
        services.AddSingleton<Background.IScheduledJob, Background.OverdueInvoiceJob>();
        services.AddSingleton<Background.IScheduledJob, Background.LowStockCheckJob>();
        services.AddSingleton<Background.IScheduledJob, Background.DailySalesSummaryJob>();
        services.AddSingleton<Background.IScheduledJob>(sp => sp.GetRequiredService<Background.TempFileCleanupJob>());
        services.AddSingleton<Background.IScheduledJob, Background.ExpiredDataCleanupJob>();
        services.AddSingleton<Background.ScheduledJobRunner>();

        // Outbox handlers: notifications and report exports. Registered here so the API and tests can run them too.
        services.AddScoped<Vyapar.Application.Inventory.IOutboxMessageHandler, Notifications.LowStockOutboxHandler>();
        services.AddScoped<Vyapar.Application.Inventory.IOutboxMessageHandler, Notifications.OrderStatusNotificationHandler>();
        services.AddScoped<Vyapar.Application.Inventory.IOutboxMessageHandler, Notifications.FulfillmentNotificationHandler>();
        services.AddScoped<Vyapar.Application.Inventory.IOutboxMessageHandler, Notifications.ReturnDecisionNotificationHandler>();
        services.AddScoped<Vyapar.Application.Inventory.IOutboxMessageHandler, Notifications.PaymentReceivedNotificationHandler>();
        services.AddScoped<Vyapar.Application.Inventory.IOutboxMessageHandler, Notifications.AnnouncementNotificationHandler>();
        services.AddScoped<Vyapar.Application.Inventory.IOutboxMessageHandler, Reporting.ReportExportOutboxHandler>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<Vyapar.Application.Reports.IReportCacheVersion, Reporting.ReportCacheVersion>();
        services.AddScoped<Vyapar.Application.Reports.IReportEngine, Reporting.ReportEngine>();
        services.AddSingleton<Vyapar.Application.Reports.IReportFileRenderer, Reporting.ReportFileRenderer>();
        services.AddScoped<Reporting.ReportExportProcessor>();
        services.AddScoped<Vyapar.Application.Reports.IReportExportStore, Reporting.ReportExportStore>();
        services.AddHealthChecks()
            .AddCheck<PostgreSqlConnectionHealthCheck>("postgresql", tags: ["ready", "database"])
            .AddCheck<RedisConnectionHealthCheck>("redis", tags: ["ready", "cache"]);

        return services;
    }
}


