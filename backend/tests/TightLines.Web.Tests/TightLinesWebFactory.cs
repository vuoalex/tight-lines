using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TightLines.Web.Data;

namespace TightLines.Web.Tests;

/// <summary>
/// Boots the real app against the PostgreSQL test database (tightlines_test) and applies migrations once.
/// </summary>
public sealed class TightLinesWebFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string FallbackConnectionString =
        "Host=localhost;Port=5432;Database=tightlines_test;Username=postgres;Password=postgres";

    public static string TestConnectionString =>
        Environment.GetEnvironmentVariable("ConnectionStrings__TestDb") is { Length: > 0 } fromEnv
            ? fromEnv
            : FallbackConnectionString;

    internal string UploadsPath { get; } = Path.Combine(Path.GetTempPath(), $"tightlines-test-uploads-{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = TestConnectionString,
                ["Storage:UploadsPath"] = UploadsPath,
                ["Seed:AdminEmail"] = AdminEmail,
                ["Seed:AdminPassword"] = AdminPassword,
                ["Seed:AdminHandle"] = "test-admin",
            });
        });
    }

    // Test-only admin account, created by IdentitySeeder at startup.
    public const string AdminEmail = "admin@tightlines.test";
    public const string AdminPassword = "admin-test-1";

    public async Task InitializeAsync()
    {
        // Migrate before the host starts: Program.cs runs IdentitySeeder on startup,
        // which needs the tables to exist.
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(TestConnectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history"))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var db = new AppDbContext(options))
        {
            await db.Database.MigrateAsync();
        }

        _ = Services; // starts the host, which runs the seeder
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        if (Directory.Exists(UploadsPath))
        {
            Directory.Delete(UploadsPath, recursive: true);
        }
    }
}
