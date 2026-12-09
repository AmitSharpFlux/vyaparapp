using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Vyapar.Api.Configuration;
using Vyapar.Api.Modules.Authentication;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Middleware;
using Vyapar.Api.Modules.SystemHealth;
using Vyapar.Api.Modules.Shops;
using Vyapar.Api.Modules.Customers;
using Vyapar.Api.Modules.Products;
using Vyapar.Api.Modules.Pricing;
using Vyapar.Api.Modules.Gst;
using Vyapar.Api.Modules.Orders;
using Vyapar.Api.Modules.Billing;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Vyapar.Infrastructure.Configuration;
using Vyapar.Infrastructure;
using Vyapar.Application.Common.Interfaces;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    options.UseUtcTimestamp = true;
});

builder.Services.AddControllers();
builder.Services.AddOptions<JwtOptions>().Bind(builder.Configuration.GetSection(JwtOptions.SectionName)).Validate(x=>x.SigningKey.Length>=32,"JWT signing key must be at least 32 characters").ValidateOnStart();
var jwt=builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()!;
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o=>o.TokenValidationParameters=new TokenValidationParameters{ValidateIssuer=true,ValidIssuer=jwt.Issuer,ValidateAudience=true,ValidAudience=jwt.Audience,ValidateIssuerSigningKey=true,IssuerSigningKey=new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),ValidateLifetime=true,ClockSkew=TimeSpan.FromSeconds(30)});
builder.Services.AddAuthorization();
builder.Services.AddVyaparSecurity(builder.Configuration);
builder.Services.AddScoped<PasswordService>();builder.Services.AddScoped<JwtTokenService>();builder.Services.AddScoped<AuthenticationService>();builder.Services.AddScoped<PasswordRecoveryService>();builder.Services.AddOptions<AppOptions>().Bind(builder.Configuration.GetSection(AppOptions.SectionName));builder.Services.AddScoped<IDevelopmentEmailService,AccountEmailService>();builder.Services.AddScoped<PermissionService>();builder.Services.AddScoped<UserAccessService>();
builder.Services.AddScoped<PermissionGuard>();builder.Services.AddScoped<ShopService>();builder.Services.AddScoped<Vyapar.Api.Modules.Staff.StaffService>();builder.Services.AddScoped<Vyapar.Api.Modules.Notifications.NotificationsService>();builder.Services.AddScoped<Vyapar.Api.Modules.Background.BackgroundMonitorService>();builder.Services.AddHealthChecks().AddCheck<Vyapar.Infrastructure.HealthChecks.WorkerHeartbeatHealthCheck>("worker", tags: ["background"]);builder.Services.AddScoped<ShopSettingsService>();
builder.Services.AddScoped<CustomerService>();builder.Services.AddScoped<CustomerDuplicateDetector>();builder.Services.AddScoped<CustomerAddressService>();builder.Services.AddScoped<CustomerCreditService>();builder.Services.AddScoped<CustomerImportService>();
builder.Services.AddScoped<ProductCategoryService>();builder.Services.AddScoped<ProductAttributeService>();builder.Services.AddScoped<ProductService>();builder.Services.AddScoped<ProductImageService>();builder.Services.AddScoped<UnitConversionService>();builder.Services.AddScoped<UnitService>();builder.Services.AddScoped<ProductVariantService>();builder.Services.AddScoped<ProductPackagingService>();builder.Services.AddScoped<ProductSkuService>();builder.Services.AddScoped<ProductSelectionService>();builder.Services.AddSingleton(TimeProvider.System);builder.Services.AddScoped<PricingContext>();builder.Services.AddScoped<PriceListService>();builder.Services.AddScoped<PriceListItemService>();builder.Services.AddScoped<PriceHistoryService>();builder.Services.AddScoped<BulkPriceUpdateService>();builder.Services.AddScoped<PriceImportService>();builder.Services.AddScoped<PricingEngineService>();builder.Services.AddScoped<CustomerPricingSupport>();builder.Services.AddScoped<CustomerPricingService>();builder.Services.AddScoped<CustomerTypePricingService>();builder.Services.AddScoped<CustomerPriceListAssignmentService>();builder.Services.AddScoped<CustomerPricingHistoryService>();
builder.Services.AddScoped<GstCalculationService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<BulkOrderService>();
builder.Services.AddScoped<OrderFulfillmentService>();
builder.Services.AddScoped<BulkOrderAmendmentService>();
builder.Services.AddScoped<BillingSupport>();
builder.Services.AddScoped<InvoiceNumberingService>();
builder.Services.AddScoped<InvoiceService>();
builder.Services.AddScoped<InvoicePdfService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<Vyapar.Api.Modules.Returns.CustomerCreditLedger>();
builder.Services.AddScoped<Vyapar.Api.Modules.Returns.ReturnSupport>();
builder.Services.AddScoped<Vyapar.Api.Modules.Returns.SalesReturnService>();
builder.Services.AddScoped<Vyapar.Api.Modules.Returns.SalesReturnApprovalService>();
builder.Services.AddScoped<Vyapar.Api.Modules.Returns.SalesReturnResolutionService>();
builder.Services.AddScoped<Vyapar.Api.Modules.Returns.CreditNoteService>();
builder.Services.AddScoped<Vyapar.Api.Modules.Returns.CustomerCreditService>();
builder.Services.AddScoped<Vyapar.Api.Modules.Returns.RefundService>();
builder.Services.AddScoped<Vyapar.Api.Modules.Inventory.InventoryContext>();
builder.Services.AddScoped<Vyapar.Api.Modules.Inventory.InventoryLedger>();
builder.Services.AddScoped<Vyapar.Api.Modules.Inventory.InventorySupport>();
builder.Services.AddScoped<Vyapar.Api.Modules.Reports.ReportService>();
builder.Services.AddOptions<Vyapar.Api.Modules.Reports.ReportOptions>().Bind(builder.Configuration.GetSection(Vyapar.Api.Modules.Reports.ReportOptions.SectionName));
builder.Services.AddScoped<Vyapar.Api.Modules.Inventory.OrderInventoryService>();
builder.Services.AddScoped<Vyapar.Application.Returns.IReturnInventoryGateway, Vyapar.Api.Modules.Inventory.InventoryReturnGateway>();
builder.Services.AddScoped<Vyapar.Api.Modules.Inventory.WarehouseService>();
builder.Services.AddScoped<Vyapar.Api.Modules.Inventory.InventoryStockService>();
builder.Services.AddScoped<Vyapar.Api.Modules.Inventory.InventoryTransactionService>();
builder.Services.AddScoped<Vyapar.Api.Modules.Inventory.StockAdjustmentService>();
builder.Services.AddScoped<Vyapar.Api.Modules.Inventory.WarehouseTransferService>();
builder.Services.AddScoped<Vyapar.Api.Modules.Inventory.StockValuationService>();
builder.Services.AddScoped<PaymentMethodService>();
builder.Services.AddScoped<ReceivablesService>();
builder.Services.AddOptions<ProductCatalogueOptions>().Bind(builder.Configuration.GetSection(ProductCatalogueOptions.SectionName)).Validate(x=>x.ProductCodeDigits is >= 4 and <= 12 && x.MaxCategoryDepth is >= 1 and <= 10 && x.MaxImageBytes is > 0 and <= 3*1024*1024 && x.MaxValuesPerAttribute is > 0 and <= 1000 && x.MaxSkusPerBulkRequest is > 0 and <= 500 && x.MaxSkuMatches is > 0 and <= 200 && !string.IsNullOrWhiteSpace(x.ProductCodePrefix),"Invalid ProductCatalogue options").ValidateOnStart();
builder.Services.AddOptions<CustomerOptions>().Bind(builder.Configuration.GetSection(CustomerOptions.SectionName)).Validate(x=>x.CodeDigits is >= 4 and <= 12 && x.MaxImportRows is > 0 and <= 20000 && x.MaxImportFileBytes is > 0 and <= 5*1024*1024,"Invalid Customers options").ValidateOnStart();
builder.Services.AddOptions<ShopDefaultsOptions>().Bind(builder.Configuration.GetSection(ShopDefaultsOptions.SectionName)).Validate(x=>x.MaxLogoBytes is > 0 and <= 2*1024*1024,"ShopDefaults:MaxLogoBytes must be between 1 byte and 2 MB").ValidateOnStart();
builder.Services.PostConfigure<FileStorageOptions>(o=>o.LocalRootPath=Path.Combine(builder.Environment.ContentRootPath,o.LocalRootPath));
builder.Services.AddSingleton<Microsoft.AspNetCore.Identity.IPasswordHasher<Vyapar.Domain.Entities.Users.User>,Microsoft.AspNetCore.Identity.PasswordHasher<Vyapar.Domain.Entities.Users.User>>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddVyaparInfrastructure(builder.Configuration);

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddPolicy("AngularDevelopment", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders("Content-Disposition") // lets the SPA read download file names (customer export/template)
            .AllowCredentials();
    });
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    var problems = SecurityHardening.ProductionConfigurationProblems(app.Configuration);
    if (problems.Count > 0)
        throw new InvalidOperationException("Unsafe configuration for " + app.Environment.EnvironmentName + ": " + string.Join(" ", problems));
    await Vyapar.Infrastructure.Persistence.DatabaseRoleGuard.EnsureRowLevelSecurityAppliesAsync(app.Configuration, CancellationToken.None);
}

app.UseVyaparSecurityHeaders();
app.UseExceptionHandler();
app.UseCors("AngularDevelopment");
app.UseAuthentication();
// After authentication so the general API limit is counted per signed-in user rather than per IP.
app.UseRateLimiter();
// Must be explicit and after UseAuthentication: otherwise ASP.NET Core auto-inserts authorization at the start
// of the pipeline, before the bearer token is read, and every [Authorize] endpoint answers 401.
app.UseAuthorization();
app.UseMiddleware<TenantResolutionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/swagger/v1/swagger.json", "Vyapar API v1"));
}

// Local development storage: serve stored files (shop logos) read-only under the configured public path.
var fileStorage=app.Services.GetRequiredService<IOptions<FileStorageOptions>>().Value;
var publicPath=new Uri(new Uri("http://placeholder"),fileStorage.PublicBaseUrl).AbsolutePath.TrimEnd('/');
if(fileStorage.IsS3)
{
    // S3: the bucket stays private. Public images are streamed from it here; private keys are never served.
    app.MapGet(publicPath+"/{**key}",async (string key,Vyapar.Application.Storage.IFileStorageService files,HttpContext context,CancellationToken ct)=>
    {
        if(key.StartsWith(Vyapar.Application.Storage.IFileStorageService.PrivatePrefix,StringComparison.OrdinalIgnoreCase)||!PublicMedia.TryGetContentType(key,out var contentType))
            return Results.NotFound();
        Stream? stream;
        try{stream=await files.OpenReadAsync(key,ct);}catch(ArgumentException){return Results.NotFound();}
        if(stream is null)return Results.NotFound();
        context.Response.Headers.XContentTypeOptions="nosniff";
        context.Response.Headers.ContentSecurityPolicy="default-src 'none'";
        context.Response.Headers.CacheControl="public,max-age=86400";
        return Results.Stream(stream,contentType);
    }).AllowAnonymous();
}
else
{
    Directory.CreateDirectory(fileStorage.LocalRootPath);
    // Confidential documents (invoice PDFs) live under the private prefix and are only served by authorized API endpoints.
    var privatePath=publicPath+"/"+Vyapar.Application.Storage.IFileStorageService.PrivatePrefix.TrimEnd('/');
    app.Use(async (context,next)=>
    {
        if(context.Request.Path.StartsWithSegments(privatePath,StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode=StatusCodes.Status404NotFound;
            return;
        }
        await next();
    });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider=new PhysicalFileProvider(fileStorage.LocalRootPath),
        RequestPath=publicPath,
        ServeUnknownFileTypes=false,
        OnPrepareResponse=context=>
        {
            context.Context.Response.Headers.XContentTypeOptions="nosniff";
            context.Context.Response.Headers.ContentSecurityPolicy="default-src 'none'";
            context.Context.Response.Headers.CacheControl="public,max-age=86400";
        }
    });
}

app.MapControllers();
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false,
    ResponseWriter = HealthCheckResponseWriter.WriteAsync
});
app.MapHealthChecks("/health/background", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("background"),
    ResponseWriter = HealthCheckResponseWriter.WriteAsync
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready"),
    ResponseWriter = HealthCheckResponseWriter.WriteAsync,
    ResultStatusCodes =
    {
        [HealthStatus.Healthy] = StatusCodes.Status200OK,
        [HealthStatus.Degraded] = StatusCodes.Status200OK,
        [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
    }
});

app.Run();

public partial class Program;

/// <summary>Only image types are served from public storage, so an uploaded file can never be delivered as a page or script.</summary>
internal static class PublicMedia
{
    private static readonly Dictionary<string,string> Types=new(StringComparer.OrdinalIgnoreCase){[".png"]="image/png",[".jpg"]="image/jpeg",[".jpeg"]="image/jpeg",[".webp"]="image/webp"};

    public static bool TryGetContentType(string key,out string contentType)=>Types.TryGetValue(Path.GetExtension(key),out contentType!);
}
