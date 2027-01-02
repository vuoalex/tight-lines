using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TightLines.Core.Enums;
using TightLines.Core.Moderation;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using static TightLines.Web.Tests.PostTestHelpers;

namespace TightLines.Web.Tests;

[Collection(WebCollection.Name)]
public class ReportEndpointsTests(TightLinesWebFactory factory)
{
    // Access and validation

    [Fact]
    public async Task OnlyMembersWhoCanSeeSomeoneElsesContentCanReportIt()
    {
        var owner = await TestMember.Register(factory);
        var member = await TestMember.Register(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var post = TextPost(owner);
        var other = TextPost(owner);
        var comment = new Comment { Post = post, AuthorId = member.Id, Body = "Hello" };
        db.AddRange(post, other, comment);
        await db.SaveChangesAsync();

        var postUrl = $"/api/posts/{post.Id}/reports";
        var commentUrl = $"/api/posts/{post.Id}/comments/{comment.Id}/reports";
        var wrongPost = $"/api/posts/{other.Id}/comments/{comment.Id}/reports";
        Assert.Equal(HttpStatusCode.Unauthorized, await ReportSpam(factory.CreateClient(), postUrl));
        Assert.Equal(HttpStatusCode.BadRequest, await ReportSpam(owner.Client, postUrl));
        Assert.Equal(HttpStatusCode.BadRequest, await ReportSpam(member.Client, commentUrl));
        Assert.Equal(HttpStatusCode.NotFound, await ReportSpam(owner.Client, wrongPost));

        await Block(owner, member);
        Assert.Equal(HttpStatusCode.NotFound, await ReportSpam(member.Client, postUrl));
        Assert.Equal(HttpStatusCode.NotFound, await ReportSpam(owner.Client, commentUrl));
        Assert.False(await db.Reports.AnyAsync(r => r.PostId == post.Id || r.CommentId == comment.Id));
    }

    [Fact]
    public async Task ReportRequiresAValidReason_AndRepeatingItPreservesTheFirstSubmission()
    {
        var owner = await TestMember.Register(factory);
        var member = await TestMember.Register(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var post = TextPost(owner);
        db.Posts.Add(post);
        await db.SaveChangesAsync();
        var url = $"/api/posts/{post.Id}/reports";

        foreach (var reason in new[] { "Other", "Unrelated", "0" })
        {
            var invalid = await member.Client.PostAsJsonAsync(url, new { reason });
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        var first = await member.Client.PostAsJsonAsync(url, new { reason = "Other", note = "  Stolen photo  " });
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, await ReportSpam(member.Client, url));
        var report = await db.Reports.SingleAsync(r => r.PostId == post.Id);
        Assert.Equal(member.Id, report.ReporterId);
        Assert.Equal(ModerationReason.Other, report.Reason);
        Assert.Equal("Stolen photo", report.Note);
    }

    // Automatic hiding

    [Fact]
    public async Task ConcurrentReportsAtThreshold_HideThePostAndPhotoFromEveryList()
    {
        var owner = await TestMember.Register(factory);
        var follower = await TestMember.Register(factory);
        var member = await TestMember.Register(factory);
        await Follow(follower, owner);
        var created = await Read(await Save(owner.Client, image: TestImages.Png()), HttpStatusCode.Created);
        var id = created.GetProperty("id").GetInt32();
        var url = $"/api/posts/{id}";
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Posts.Where(p => p.Id == id).ExecuteUpdateAsync(s =>
            s.SetProperty(p => p.ImageReviewStatus, ImageReviewStatus.Approved));
        await SeedReports(db, ModerationRules.AutoHideThreshold - 2, postId: id);
        Assert.Equal(HttpStatusCode.OK, (await follower.Client.GetAsync(url + "/image")).StatusCode);

        // Both reports must count even if they arrive together.
        var results = await Task.WhenAll(ReportSpam(follower.Client, url + "/reports"),
            ReportSpam(member.Client, url + "/reports"));
        Assert.All(results, status => Assert.Equal(HttpStatusCode.NoContent, status));
        Assert.Equal(ModerationRules.AutoHideThreshold, await db.Reports.CountAsync(r => r.PostId == id));
        var post = await db.Posts.SingleAsync(p => p.Id == id);
        Assert.Equal(ModerationStatus.AutoHidden, post.ModerationStatus);
        Assert.Equal(2, post.Version);
        Assert.Null(post.UpdatedAt);

        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await follower.Client.GetAsync(url + "/image")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await ReportSpam(member.Client, url + "/reports"));
        foreach (var list in new[] { "/api/gallery", "/api/feed", owner.ProfilePosts })
        {
            var page = await Read(await follower.Client.GetAsync(list));
            Assert.DoesNotContain(page.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetInt32() == id);
        }
    }

    [Fact]
    public async Task PostOwnerCanReportAComment_AndOnlyThatCommentDisappearsAtThreshold()
    {
        var owner = await TestMember.Register(factory);
        var member = await TestMember.Register(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var post = TextPost(owner);
        var comment = new Comment { Post = post, AuthorId = member.Id, Body = "Spam" };
        db.Comments.Add(comment);
        await db.SaveChangesAsync();
        await SeedReports(db, ModerationRules.AutoHideThreshold - 1, commentId: comment.Id);

        var url = $"/api/posts/{post.Id}";
        var before = await Read(await owner.Client.GetAsync(url));
        Assert.Equal(1, before.GetProperty("commentCount").GetInt32());
        Assert.Equal(HttpStatusCode.NoContent, await ReportSpam(owner.Client, $"{url}/comments/{comment.Id}/reports"));

        var after = await Read(await member.Client.GetAsync(url));
        Assert.Equal(0, after.GetProperty("commentCount").GetInt32());
        Assert.Empty((await Read(await owner.Client.GetAsync(url + "/comments"))).GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.DeleteAsync($"{url}/comments/{comment.Id}")).StatusCode);
        Assert.Equal(ModerationStatus.AutoHidden, await db.Comments.Where(c => c.Id == comment.Id)
            .Select(c => c.ModerationStatus).SingleAsync());
    }

    private static async Task<HttpStatusCode> ReportSpam(HttpClient client, string url) =>
        (await client.PostAsJsonAsync(url, new { reason = "Spam" })).StatusCode;

    // Seed distinct reporters directly. Only the members submitting the final reports need sessions.
    private static async Task SeedReports(AppDbContext db, int count, int? postId = null, int? commentId = null)
    {
        var reporters = Enumerable.Range(1, count).Select(i => new AppUser { DisplayName = $"Reporter {i}" }).ToArray();
        db.Users.AddRange(reporters);
        await db.SaveChangesAsync();
        db.Reports.AddRange(reporters.Select(user => new Report
        {
            ReporterId = user.Id, PostId = postId, CommentId = commentId, Reason = ModerationReason.Spam,
        }));
        await db.SaveChangesAsync();
    }
}
