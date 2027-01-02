using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TightLines.Core.Enums;
using TightLines.Core.Moderation;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<int>, int>(options)
{
    public DbSet<Follow> Follows => Set<Follow>();
    public DbSet<Friendship> Friendships => Set<Friendship>();
    public DbSet<Block> Blocks => Set<Block>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<Like> Likes => Set<Like>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<ModerationAction> ModerationActions => Set<ModerationAction>();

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
            user.Property(u => u.IsBanned).HasDefaultValue(false);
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

        builder.Entity<Post>(post =>
        {
            post.HasOne(p => p.Author).WithMany().HasForeignKey(p => p.AuthorId);
            post.HasOne<ModerationAction>().WithMany().HasForeignKey(p => p.ImageRejectionId);
            post.Property(p => p.Text).HasMaxLength(Post.MaxTextLength);
            post.Property(p => p.Species).HasMaxLength(Post.MaxSpeciesLength);
            post.Property(p => p.Weight).HasPrecision(7, 3);
            post.Property(p => p.Location).HasMaxLength(Post.MaxLocationLength);
            post.Property(p => p.ImageKey).HasMaxLength(256);
            post.Property(p => p.ImageAltText).HasMaxLength(Post.MaxAltTextLength);
            post.Property(p => p.Version).IsConcurrencyToken();
            post.HasIndex(p => new { p.CreatedAt, p.Id }).IsDescending();
            post.HasIndex(p => new { p.AuthorId, p.CreatedAt, p.Id }).IsDescending(false, true, true);

            post.ToTable(t =>
            {
                t.HasCheckConstraint("ck_posts_weight", "weight > 0");
                t.HasCheckConstraint("ck_posts_image_alt", "image_key IS NOT NULL OR image_alt_text IS NULL");
                t.HasCheckConstraint("ck_posts_image_rejection", "image_rejection_id IS NULL OR image_review_status = 'Rejected'");
                t.HasCheckConstraint("ck_posts_image_review", """
                    visibility IN ('Private', 'Friends', 'Followers', 'Public') AND
                    CASE WHEN visibility = 'Public' AND image_key IS NOT NULL
                        THEN image_review_status IN ('Pending', 'Approved', 'Rejected')
                        ELSE image_review_status = 'NotRequired'
                    END
                    """);
            });
        });

        builder.Entity<Like>(like =>
        {
            // The key allows one like per member and post, even when two requests arrive at once.
            like.HasKey(l => new { l.PostId, l.UserId });
            like.HasOne<Post>().WithMany().HasForeignKey(l => l.PostId);
            like.HasOne(l => l.User).WithMany().HasForeignKey(l => l.UserId);
            like.HasIndex(l => new { l.PostId, l.CreatedAt, l.UserId }).IsDescending(false, true, true);
        });

        builder.Entity<Comment>(comment =>
        {
            comment.HasOne(c => c.Post).WithMany().HasForeignKey(c => c.PostId);
            comment.HasOne(c => c.Author).WithMany().HasForeignKey(c => c.AuthorId);
            comment.Property(c => c.Body).HasMaxLength(Comment.MaxBodyLength);
            comment.Property(c => c.ModerationStatus).HasDefaultValue(ModerationStatus.Active);
            comment.HasIndex(c => new { c.PostId, c.CreatedAt, c.Id }).IsDescending(false, true, true);
        });

        builder.Entity<Report>(report =>
        {
            report.HasOne<AppUser>().WithMany().HasForeignKey(r => r.ReporterId);
            report.HasOne<Post>().WithMany().HasForeignKey(r => r.PostId).OnDelete(DeleteBehavior.Cascade);
            report.HasOne<Comment>().WithMany().HasForeignKey(r => r.CommentId).OnDelete(DeleteBehavior.Cascade);
            report.HasOne<ModerationAction>().WithMany().HasForeignKey(r => r.ClosingActionId);
            report.Property(r => r.Note).HasMaxLength(ModerationRules.MaxNoteLength);

            report.ToTable(t =>
            {
                t.HasCheckConstraint("ck_reports_one_target", "(post_id IS NULL) <> (comment_id IS NULL)");
                t.HasCheckConstraint("ck_reports_closing_action", """
                    (status = 'Open' AND closing_action_id IS NULL) OR
                    (status IN ('Dismissed', 'Resolved') AND closing_action_id IS NOT NULL)
                    """);
            });

            // Closed reports still prevent a second report by the same member.
            report.HasIndex(r => new { r.PostId, r.ReporterId }).IsUnique().HasFilter("post_id IS NOT NULL");
            report.HasIndex(r => new { r.CommentId, r.ReporterId }).IsUnique().HasFilter("comment_id IS NOT NULL");
            report.HasIndex(r => new { r.PostId, r.CommentId, r.CreatedAt, r.Id }).HasFilter("status = 'Open'");
        });

        builder.Entity<ModerationAction>(action =>
        {
            action.HasOne<AppUser>().WithMany().HasForeignKey(a => a.AdminId).OnDelete(DeleteBehavior.Restrict);
            action.HasOne<ModerationAction>().WithOne().HasForeignKey<ModerationAction>(a => a.ReversesActionId);
            action.Property(a => a.Note).HasMaxLength(ModerationRules.MaxNoteLength);
            action.Property(a => a.ReviewedImageKey).HasMaxLength(256);
            action.HasIndex(a => new { a.CreatedAt, a.Id }).IsDescending();
            action.HasIndex(a => new { a.TargetType, a.TargetId, a.Id });
        });
    }
}
