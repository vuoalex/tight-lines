using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TightLines.Core.Enums;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Tests;

/// <summary>Checks what PostgreSQL itself does with likes and comments. The test rolls back its rows.</summary>
[Collection(WebCollection.Name)]
public class InteractionConstraintTests(TightLinesWebFactory factory)
{
    [Fact]
    public async Task DeletingAPost_RemovesOnlyItsOwnInteractions()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var (alice, bob, deletedPost, keptPost) = await SeedMembersAndPosts(db);

        // The same members interact with both posts. A member can comment more than once.
        db.Likes.AddRange(
            new Like { PostId = deletedPost.Id, UserId = alice.Id },
            new Like { PostId = deletedPost.Id, UserId = bob.Id },
            new Like { PostId = keptPost.Id, UserId = bob.Id });
        db.Comments.AddRange(
            new Comment { PostId = deletedPost.Id, AuthorId = bob.Id, Body = "Nice pike!" },
            new Comment { PostId = deletedPost.Id, AuthorId = bob.Id, Body = "Which lure?" },
            new Comment { PostId = keptPost.Id, AuthorId = bob.Id, Body = "Nice perch!" });
        await db.SaveChangesAsync();

        // Delete directly in PostgreSQL, so that EF cannot remove the tracked interactions itself.
        await db.Posts.Where(p => p.Id == deletedPost.Id).ExecuteDeleteAsync();

        Assert.False(await db.Likes.AnyAsync(l => l.PostId == deletedPost.Id));
        Assert.False(await db.Comments.AnyAsync(c => c.PostId == deletedPost.Id));
        Assert.Equal([bob.Id], await db.Likes.Where(l => l.PostId == keptPost.Id).Select(l => l.UserId).ToListAsync());
        Assert.Equal(["Nice perch!"],
            await db.Comments.Where(c => c.PostId == keptPost.Id).Select(c => c.Body).ToListAsync());
    }

    private static async Task<(AppUser Alice, AppUser Bob, Post First, Post Second)> SeedMembersAndPosts(AppDbContext db)
    {
        var alice = new AppUser { DisplayName = "Alice" };
        var bob = new AppUser { DisplayName = "Bob" };
        var first = NewPost(alice);
        var second = NewPost(alice);
        db.AddRange(alice, bob, first, second);
        await db.SaveChangesAsync();
        return (alice, bob, first, second);
    }

    private static Post NewPost(AppUser author) => new()
    {
        Author = author,
        Text = "A morning catch",
        Visibility = VisibilityLevel.Public,
        ImageReviewStatus = ImageReviewStatus.NotRequired,
    };
}
