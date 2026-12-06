using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PayCore.Infrastructure.Data;

public sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        string connectionString = Environment.GetEnvironmentVariable("PAYCORE_CONNECTION")
            ?? throw new InvalidOperationException("Set PAYCORE_CONNECTION before creating the database context.");

        DbContextOptionsBuilder<AppDbContext> options = new();
        _ = options.UseNpgsql(connectionString);

        return new AppDbContext(options.Options);
    }
}
