using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Vyapar.Infrastructure.Persistence;

public sealed class VyaparDbContextFactory : IDesignTimeDbContextFactory<VyaparDbContext>
{
    public VyaparDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__VyaparDatabase")
            ?? "Host=localhost;Port=5432;Database=vyapar;Username=vyapar;Password=vyapar_local_only";

        var options = new DbContextOptionsBuilder<VyaparDbContext>()
            .UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(VyaparDbContext).Assembly.FullName))
            .Options;

        return new VyaparDbContext(options, new TenantContext());
    }
}

