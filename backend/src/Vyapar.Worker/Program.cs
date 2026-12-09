using Vyapar.Infrastructure;
using Vyapar.Worker.BackgroundJobs.Outbox;
using Vyapar.Worker.BackgroundJobs.Scheduling;
using Vyapar.Worker.BackgroundJobs.SystemHealth;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    options.UseUtcTimestamp = true;
});

builder.Services.Configure<HostOptions>(options =>
{
    options.ShutdownTimeout = TimeSpan.FromSeconds(30);
});

// Infrastructure registers the outbox dispatcher, its handlers, notifications and the scheduled jobs; the worker only
// hosts the loops that drive them, so no business logic lives here.
builder.Services.AddVyaparInfrastructure(builder.Configuration);
builder.Services.AddHostedService<WorkerHealthMonitorService>();
builder.Services.AddHostedService<WorkerHeartbeatService>();
builder.Services.AddHostedService<OutboxDispatcherService>();
builder.Services.AddHostedService<ScheduledJobService>();

var host = builder.Build();
if (!builder.Environment.IsDevelopment())
{
    // Tenant isolation depends on row-level security: never run with a role that bypasses it.
    await Vyapar.Infrastructure.Persistence.DatabaseRoleGuard.EnsureRowLevelSecurityAppliesAsync(builder.Configuration, CancellationToken.None);
}

await host.RunAsync();
