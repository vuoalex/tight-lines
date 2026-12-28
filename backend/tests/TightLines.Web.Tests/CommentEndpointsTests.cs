using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using static TightLines.Web.Tests.PostTestHelpers;

namespace TightLines.Web.Tests;

/// <summary>
/// Covers comments on posts, who may delete them and how blocks hide them.
/// PostEndpointsTests covers access to the post itself.
/// </summary>
[Collection(WebCollection.Name)]
public class CommentEndpointsTests(TightLinesWebFactory factory)
{
    // Reading and writing

    [Fact]
    public async Task Members_CanComment_AndGuestsCanOnlyRead()
    {
        var author = await TestMember.Register(factory);
        var commenter = await TestMember.Register(factory);
        var guest = factory.CreateClient();
        // A comment is signed even when the commenter's profile is Private.
        await commenter.SetVisibility("Private");
        var comments = await CreatePost(author);

        var created = await Read(
            await commenter.Client.PostAsJsonAsync(comments, new { body = "  Nice pike!\nWhich lure?  " }),
            HttpStatusCode.Created);
        Assert.Equal(1, created.GetProperty("commentCount").GetInt32());
        Assert.True(created.GetProperty("comment").GetProperty("canDelete").GetBoolean());

        var page = await Read(await guest.GetAsync(comments));
        Assert.Equal(1, page.GetProperty("commentCount").GetInt32());
        var comment = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal("Nice pike!\nWhich lure?", comment.GetProperty("body").GetString());
        Assert.Equal(commenter.Handle, comment.GetProperty("author").GetProperty("handle").GetString());
        Assert.False(comment.GetProperty("canDelete").GetBoolean());

        var commentUrl = $"{comments}/{comment.GetProperty("id").GetInt32()}";
        var guestComment = await guest.PostAsJsonAsync(comments, new { body = "Hello" });
        Assert.Equal(HttpStatusCode.Unauthorized, guestComment.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.DeleteAsync(commentUrl)).StatusCode);
    }

    [Fact]
    public async Task BlankAndTooLongComments_AreRejected()
    {
        var author = await TestMember.Register(factory);
        var comments = await CreatePost(author);

        foreach (var body in new[] { "   ", new string('x', 1001) })
        {
            var problem = await Read(
                await author.Client.PostAsJsonAsync(comments, new { body }), HttpStatusCode.BadRequest);
            Assert.True(problem.GetProperty("errors").TryGetProperty("body", out _));
        }

        await AssertComments(author.Client, comments);
    }

    [Fact]
    public async Task Comments_ArePagedNewestFirst()
    {
        var author = await TestMember.Register(factory);
        var guest = factory.CreateClient();
        var comments = await CreatePost(author);
        var newestFirst = new List<int>();
        for (var i = 0; i < 22; i++)
        {
            newestFirst.Insert(0, await Comment(author, comments));
        }

        var firstPage = await Read(await guest.GetAsync(comments));
        var secondPage = await Read(
            await guest.GetAsync($"{comments}?cursor={firstPage.GetProperty("nextCursor").GetString()}"));

        Assert.Equal(newestFirst[..20], CommentIds(firstPage));
        Assert.Equal(newestFirst[20..], CommentIds(secondPage));
        Assert.Equal(JsonValueKind.Null, secondPage.GetProperty("nextCursor").ValueKind);
        // The count covers all pages.
        Assert.Equal(22, firstPage.GetProperty("commentCount").GetInt32());
        Assert.Equal(22, secondPage.GetProperty("commentCount").GetInt32());
    }

    // Deletion

    [Fact]
    public async Task Comment_CanBeDeletedByItsAuthorAndThePostOwnerOnly()
    {
        var owner = await TestMember.Register(factory);
        var commenter = await TestMember.Register(factory);
        var stranger = await TestMember.Register(factory);
        var comments = await CreatePost(owner);
        var first = await Comment(commenter, comments);
        var second = await Comment(commenter, comments);
        var ownersComment = await Comment(owner, comments);

        // Commenting on a post gives no control over what others write there.
        await Read(await stranger.Client.DeleteAsync($"{comments}/{first}"), HttpStatusCode.NotFound);
        await Read(await commenter.Client.DeleteAsync($"{comments}/{ownersComment}"), HttpStatusCode.NotFound);
        await AssertComments(stranger.Client, comments, ownersComment, second, first);

        var afterCommenter = await Read(await commenter.Client.DeleteAsync($"{comments}/{first}"));
        Assert.Equal(2, afterCommenter.GetProperty("commentCount").GetInt32());
        var afterOwner = await Read(await owner.Client.DeleteAsync($"{comments}/{second}"));
        Assert.Equal(1, afterOwner.GetProperty("commentCount").GetInt32());
        await AssertComments(stranger.Client, comments, ownersComment);
    }

    // Blocks and access

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BlockBetweenViewerAndCommenter_HidesTheCommentFromThatViewerOnly(bool viewerBlocks)
    {
        var owner = await TestMember.Register(factory);
        var commenter = await TestMember.Register(factory);
        var viewer = await TestMember.Register(factory);
        var comments = await CreatePost(owner);
        var hidden = await Comment(commenter, comments);
        var visible = await Comment(owner, comments);
        var (blocker, blocked) = viewerBlocks ? (viewer, commenter) : (commenter, viewer);

        await Block(blocker, blocked);

        await AssertComments(viewer.Client, comments, visible);
        await AssertComments(owner.Client, comments, visible, hidden);
        await AssertComments(factory.CreateClient(), comments, visible, hidden);

        (await blocker.Client.DeleteAsync(blocked.Block)).EnsureSuccessStatusCode();
        await AssertComments(viewer.Client, comments, visible, hidden);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BlockBetweenPostOwnerAndCommenter_HidesTheCommentFromEveryone(bool ownerBlocks)
    {
        var owner = await TestMember.Register(factory);
        var commenter = await TestMember.Register(factory);
        var stranger = await TestMember.Register(factory);
        var guest = factory.CreateClient();
        var comments = await CreatePost(owner);
        var comment = await Comment(commenter, comments);
        var (blocker, blocked) = ownerBlocks ? (owner, commenter) : (commenter, owner);

        await Block(blocker, blocked);

        foreach (var viewer in new[] { guest, stranger.Client, owner.Client })
        {
            await AssertComments(viewer, comments);
        }
        await Read(await owner.Client.DeleteAsync($"{comments}/{comment}"), HttpStatusCode.NotFound);

        // The comment returns when the block is lifted, and the owner can then delete it.
        (await blocker.Client.DeleteAsync(blocked.Block)).EnsureSuccessStatusCode();
        await AssertComments(guest, comments, comment);
        await Read(await owner.Client.DeleteAsync($"{comments}/{comment}"));
        await AssertComments(guest, comments);
    }

    [Fact]
    public async Task LosingAccessToThePost_ClosesItsComments()
    {
        var author = await TestMember.Register(factory);
        var follower = await TestMember.Register(factory);
        await Follow(follower, author);
        var comments = await CreatePost(author, "Followers");
        var comment = await Comment(follower, comments);

        // An earlier comment gives no access once the relationship ends, not even to delete it.
        (await follower.Client.DeleteAsync(author.Follow)).EnsureSuccessStatusCode();
        await Read(await follower.Client.GetAsync(comments), HttpStatusCode.NotFound);
        await Read(await follower.Client.PostAsJsonAsync(comments, new { body = "Hello" }), HttpStatusCode.NotFound);
        await Read(await follower.Client.DeleteAsync($"{comments}/{comment}"), HttpStatusCode.NotFound);

        await AssertComments(author.Client, comments, comment);
    }

    [Fact]
    public async Task PostGoesPrivateDuringCommentSave_CommentIsNotPublished()
    {
        var owner = await TestMember.Register(factory);
        var post = await Read(await Save(owner.Client), HttpStatusCode.Created);
        var postId = post.GetProperty("id").GetInt32();
        var comments = $"/api/posts/{postId}/comments";

        // The owner edits the post in a separate request after the commenter passed the access check.
        var change = new MakePostPrivate(owner, postId);
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(change))));
        var commenter = await TestMember.Register(host);

        var response = await commenter.Client.PostAsJsonAsync(comments, new { body = "Nice!" });
        await Read(response, HttpStatusCode.NotFound);
        await AssertComments(owner.Client, comments);
    }

    private sealed class MakePostPrivate(TestMember owner, int postId) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<Comment>().Any(e => e.State == EntityState.Added))
            {
                await Read(await Save(owner.Client, postId, "Private", 1, "Keep"));
            }
            return result;
        }
    }

    // Reading comments

    /// <summary>Checks the complete list, newest first, and that the count matches it.</summary>
    private static async Task AssertComments(HttpClient viewer, string comments, params int[] expectedIds)
    {
        var page = await Read(await viewer.GetAsync(comments));
        Assert.Equal(expectedIds, CommentIds(page));
        Assert.Equal(expectedIds.Length, page.GetProperty("commentCount").GetInt32());
    }

    private static int[] CommentIds(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(c => c.GetProperty("id").GetInt32()).ToArray();

    // Test data

    /// <summary>Creates a post and returns the URL of its comments.</summary>
    private static async Task<string> CreatePost(TestMember author, string visibility = "Public")
    {
        var post = await Read(await Save(author.Client, visibility: visibility), HttpStatusCode.Created);
        return $"/api/posts/{post.GetProperty("id").GetInt32()}/comments";
    }

    private static async Task<int> Comment(TestMember member, string comments)
    {
        var created = await Read(
            await member.Client.PostAsJsonAsync(comments, new { body = "Nice catch!" }), HttpStatusCode.Created);
        return created.GetProperty("comment").GetProperty("id").GetInt32();
    }
}
