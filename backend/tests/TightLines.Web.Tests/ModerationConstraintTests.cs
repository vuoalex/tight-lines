using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TightLines.Core.Enums;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Tests;

[Collection(WebCollection.Name)]
public class ModerationConstraintTests(TightLinesWebFactory factory)
{
    [Fact]
    public async Task Reports_RequireOneTargetAndStayUniqueAfterDismissal()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var reporter = new AppUser { DisplayName = "Alice" };
        var post = new Post { Author = new AppUser { DisplayName = "Bob" }, Text = "A day out" };
        var comment = new Comment { Post = post, Author = post.Author, Body = "More photos tomorrow" };
        db.AddRange(reporter, post, comment);
        await db.SaveChangesAsync();

        var dismissal = new ModerationAction
        {
            AdminId = await db.Users.Where(u => u.Email == TightLinesWebFactory.AdminEmail).Select(u => u.Id).SingleAsync(),
            Kind = ModerationActionKind.Dismiss,
            TargetType = ModerationTarget.Post,
            TargetId = post.Id,
        };
        db.ModerationActions.Add(dismissal);
        await db.SaveChangesAsync();

        // The same person can report the post and a comment on it independently.
        db.Reports.AddRange(
            new Report
            {
                ReporterId = reporter.Id, PostId = post.Id, Reason = ModerationReason.Spam,
                Status = ReportStatus.Dismissed, ClosingActionId = dismissal.Id,
            },
            new Report { ReporterId = reporter.Id, CommentId = comment.Id, Reason = ModerationReason.Spam });
        await db.SaveChangesAsync();

        await AssertRejected(db, new Report { ReporterId = reporter.Id }, "ck_reports_one_target");
        await AssertRejected(db, new Report { ReporterId = reporter.Id, PostId = post.Id, CommentId = comment.Id },
            "ck_reports_one_target");
        await AssertRejected(db, new Report { ReporterId = reporter.Id, PostId = post.Id },
            "ix_reports_post_id_reporter_id");
        await AssertRejected(db, new Report { ReporterId = reporter.Id, CommentId = comment.Id },
            "ix_reports_comment_id_reporter_id");

        // Delete in PostgreSQL so EF cannot cascade tracked entities on our behalf.
        await db.Posts.Where(p => p.Id == post.Id).ExecuteDeleteAsync();
        Assert.False(await db.Reports.AnyAsync(r => r.ReporterId == reporter.Id));
        Assert.True(await db.ModerationActions.AnyAsync(a => a.Id == dismissal.Id));
    }

    private static async Task AssertRejected(AppDbContext db, Report report, string constraint)
    {
        db.ChangeTracker.Clear();
        db.Reports.Add(report);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(constraint, Assert.IsType<PostgresException>(error.InnerException).ConstraintName);
    }
}
