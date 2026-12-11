using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<int>, int>(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Store enums by name ('Friends' instead of EF Core's default numeric value).
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Identity sets explicit PascalCase table/index names ("AspNetUsers", "UserNameIndex"),
        // which the snake_case naming convention does not rewrite, so we rename them here.
        builder.Entity<IdentityRole<int>>(role =>
        {
            role.ToTable("roles");
            role.HasIndex(r => r.NormalizedName).HasDatabaseName("ix_roles_normalized_name");
        });
        builder.Entity<IdentityRoleClaim<int>>().ToTable("role_claims");
        builder.Entity<IdentityUserClaim<int>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<int>>().ToTable("user_logins");
        builder.Entity<IdentityUserRole<int>>().ToTable("user_roles");
        builder.Entity<IdentityUserToken<int>>().ToTable("user_tokens");

        builder.Entity<AppUser>(user =>
        {
            user.ToTable("users");
            user.HasIndex(u => u.NormalizedUserName).HasDatabaseName("ix_users_normalized_user_name");
            user.HasIndex(u => u.NormalizedEmail).HasDatabaseName("ix_users_normalized_email");

            user.Property(u => u.Handle).HasMaxLength(32).IsRequired();
            user.HasIndex(u => u.Handle).IsUnique();
            user.Property(u => u.DisplayName).HasMaxLength(64).IsRequired();
            user.Property(u => u.Bio).HasMaxLength(500);
            user.Property(u => u.AvatarKey).HasMaxLength(256);
        });
    }
}
