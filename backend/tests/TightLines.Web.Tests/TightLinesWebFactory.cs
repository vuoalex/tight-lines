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

    private readonly string _uploadsPath = Path.Combine(Path.GetTempPath(), "tightlines-test-uploads");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = TestConnectionString,
                ["Storage:UploadsPath"] = _uploadsPath,
            });
        });
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;
}
