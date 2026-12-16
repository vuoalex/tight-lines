using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<int>, int>(options)
{
    public DbSet<Follow> Follows => Set<Follow>();
    public DbSet<Friendship> Friendships => Set<Friendship>();
    public DbSet<Block> Blocks => Set<Block>();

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

            user.Property(u => u.DisplayName).HasMaxLength(64).IsRequired();
            user.Property(u => u.Bio).HasMaxLength(500);
            user.Property(u => u.AvatarKey).HasMaxLength(256);
        });

        builder.Entity<Follow>(follow =>
        {
            follow.HasKey(f => new { f.FollowerId, f.FolloweeId });
            follow.HasOne<AppUser>().WithMany().HasForeignKey(f => f.FollowerId);
            follow.HasOne<AppUser>().WithMany().HasForeignKey(f => f.FolloweeId);
            follow.ToTable(t => t.HasCheckConstraint("ck_follows_distinct_users", "follower_id <> followee_id"));
        });

        builder.Entity<Friendship>(friendship =>
        {
            friendship.HasKey(f => new { f.RequesterId, f.AddresseeId });
            friendship.HasOne<AppUser>().WithMany().HasForeignKey(f => f.RequesterId);
            friendship.HasOne<AppUser>().WithMany().HasForeignKey(f => f.AddresseeId);
            friendship.ToTable(t => t.HasCheckConstraint("ck_friendships_distinct_users", "requester_id <> addressee_id"));
        });

        builder.Entity<Block>(block =>
        {
            block.HasKey(b => new { b.BlockerId, b.BlockedId });
            block.HasOne<AppUser>().WithMany().HasForeignKey(b => b.BlockerId);
            block.HasOne<AppUser>().WithMany().HasForeignKey(b => b.BlockedId);
            block.ToTable(t => t.HasCheckConstraint("ck_blocks_distinct_users", "blocker_id <> blocked_id"));
        });
    }
}
