using Vyapar.Infrastructure;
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
builder.Services.AddVyaparInfrastructure(builder.Configuration);
builder.Services.AddHostedService<WorkerHealthMonitorService>();

var host = builder.Build();
await host.RunAsync();
