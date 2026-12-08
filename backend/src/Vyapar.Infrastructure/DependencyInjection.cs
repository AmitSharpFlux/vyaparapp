using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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

        services.AddDbContext<VyaparDbContext>((sp, options) =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(VyaparDbContext).Assembly.FullName))
                .AddInterceptors(sp.GetRequiredService<TenantTransactionInterceptor>()));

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
        services.AddScoped<Vyapar.Application.Returns.IReturnInventoryGateway, Persistence.Repositories.Returns.DeferredReturnInventoryGateway>();
        services.AddOptions<InvoicePdfOptions>().Bind(configuration.GetSection(InvoicePdfOptions.SectionName));
        services.AddSingleton<IInvoicePdfRenderer, QuestInvoicePdfRenderer>();
        services.AddSingleton<ITabularFileService, TabularFileService>();

        services.AddOptions<FileStorageOptions>()
            .Bind(configuration.GetSection(FileStorageOptions.SectionName))
            .Validate(options => options.Provider == "Local", "Only the 'Local' file storage provider is implemented")
            .ValidateOnStart();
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

        services.AddScoped<ICacheService, RedisCacheService>();
        services.AddHealthChecks()
            .AddCheck<PostgreSqlConnectionHealthCheck>("postgresql", tags: ["ready", "database"])
            .AddCheck<RedisConnectionHealthCheck>("redis", tags: ["ready", "cache"]);

        return services;
    }
}


