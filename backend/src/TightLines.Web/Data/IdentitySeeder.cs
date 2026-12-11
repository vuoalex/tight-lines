using Microsoft.AspNetCore.Identity;
using Npgsql;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Data;

/// <summary>
/// Idempotent startup seed: ensures the roles exist and, when <c>Seed:AdminEmail</c> and
/// <c>Seed:AdminPassword</c> are both configured, ensures that admin account exists with both roles.
/// </summary>
public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(IdentitySeeder));

        try
        {
            await EnsureRolesAsync(provider.GetRequiredService<RoleManager<IdentityRole<int>>>(), logger);
            await EnsureAdminAsync(
                provider.GetRequiredService<UserManager<AppUser>>(),
                provider.GetRequiredService<IConfiguration>(),
                logger);
        }
        catch (NpgsqlException ex)
        {
            // Database down or not migrated yet: keep the app up so /api/health can report it.
            logger.LogError(ex, "Identity seeding skipped: the database is unreachable or not migrated.");
        }
    }

    private static async Task EnsureRolesAsync(RoleManager<IdentityRole<int>> roleManager, ILogger logger)
    {
        foreach (var role in AppRoles.All)
        {
            if (await roleManager.RoleExistsAsync(role))
            {
                continue;
            }

            var result = await roleManager.CreateAsync(new IdentityRole<int>(role));
            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"Could not create role '{role}': {Describe(result)}");
            }

            logger.LogInformation("Created role {Role}.", role);
        }
    }

    private static async Task EnsureAdminAsync(UserManager<AppUser> userManager, IConfiguration config, ILogger logger)
    {
        var email = config["Seed:AdminEmail"];
        var password = config["Seed:AdminPassword"];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            var handle = config["Seed:AdminHandle"] is { Length: > 0 } configured ? configured : "admin";
            user = new AppUser { UserName = handle, Email = email, DisplayName = handle };

            var created = await userManager.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                logger.LogWarning("Admin seed skipped: could not create the admin user: {Errors}", Describe(created));
                return;
            }

            logger.LogInformation("Created seeded admin user {Handle}.", handle);
        }

        foreach (var role in AppRoles.All)
        {
            if (!await userManager.IsInRoleAsync(user, role))
            {
                await userManager.AddToRoleAsync(user, role);
            }
        }
    }

    private static string Describe(IdentityResult result) =>
        string.Join(" ", result.Errors.Select(e => $"{e.Code}: {e.Description}"));
}
