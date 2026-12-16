using Microsoft.AspNetCore.Identity;
using Npgsql;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Data;

/// <summary>
/// Ensures the roles exist and optionally creates a new admin. Never promotes existing users.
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
                provider.GetRequiredService<AppDbContext>(),
                provider.GetRequiredService<UserManager<AppUser>>(),
                provider.GetRequiredService<IConfiguration>(),
                logger, ct);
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

    private static async Task EnsureAdminAsync(
        AppDbContext db, UserManager<AppUser> userManager, IConfiguration config, ILogger logger, CancellationToken ct)
    {
        var email = config["Seed:AdminEmail"];
        var password = config["Seed:AdminPassword"];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        // A matching email alone does not establish ownership of an existing account.
        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
        {
            if (!await userManager.IsInRoleAsync(existing, AppRoles.Admin))
            {
                logger.LogWarning("Admin seed skipped: the configured email belongs to an existing non-admin account.");
            }
            return;
        }

        var handle = config["Seed:AdminHandle"] is { Length: > 0 } configured ? configured : "admin";
        var user = new AppUser { UserName = handle, Email = email, DisplayName = handle };

        // Identity saves each operation separately. Disposing without a commit rolls back both.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var created = await userManager.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            logger.LogWarning("Admin seed skipped: could not create the admin user: {Errors}", Describe(created));
            return;
        }

        var assigned = await userManager.AddToRolesAsync(user, [AppRoles.Member, AppRoles.Admin]);
        if (!assigned.Succeeded)
        {
            logger.LogWarning("Admin seed skipped: could not assign roles: {Errors}", Describe(assigned));
            return;
        }

        await transaction.CommitAsync(ct);
        logger.LogInformation("Created seeded admin user {Handle}.", handle);
    }

    private static string Describe(IdentityResult result) =>
        string.Join(" ", result.Errors.Select(e => $"{e.Code}: {e.Description}"));
}
