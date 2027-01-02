using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TightLines.Core.Enums;
using TightLines.Core.Moderation;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using static TightLines.Web.Tests.PostTestHelpers;

namespace TightLines.Web.Tests;

[Collection(WebCollection.Name)]
public class AdminModerationTests(TightLinesWebFactory factory)
{
    private const string Images = "/api/admin/images";
    private const string Reports = "/api/admin/reports";
    private const string History = "/api/admin/history";

    // Photo review

    [Fact]
    public async Task AdminCanReviewRestrictedPhoto_OnlyOwnerReceivesRejectionFeedback()
    {
        var admin = await SignInAdmin();
        var owner = await TestMember.Register(factory);
        var follower = await TestMember.Register(factory);
        await Follow(follower, owner);
        var created = await Read(await Save(owner.Client, image: TestImages.Png(), text: ""), HttpStatusCode.Created);
        var id = created.GetProperty("id").GetInt32();
        var post = $"/api/posts/{id}";
        var photo = $"{Images}/{id}";

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(Images + "/pending")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await follower.Client.GetAsync(photo + "?version=1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.Client.PostAsJsonAsync(photo + "/approve", new { version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(post + "/image")).StatusCode);
        var image = await admin.GetAsync(photo + "?version=1");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.True(image.Headers.CacheControl?.NoStore);

        var rejected = await admin.PostAsJsonAsync(photo + "/reject",
            new { version = 1, reason = "Unrelated", note = "  Please share a trip photo.  " });
        Assert.Equal(HttpStatusCode.NoContent, rejected.StatusCode);
        var own = await Read(await owner.Client.GetAsync(post));
        Assert.Equal("Please share a trip photo.", own.GetProperty("imageRejection").GetProperty("note").GetString());
        Assert.False(own.TryGetProperty("imageKey", out _));
        var shared = await Read(await follower.Client.GetAsync(post));
        Assert.False(shared.TryGetProperty("imageRejection", out _));

        // Even a fresh version cannot make an earlier decision apply to a replacement.
        var decision = await LatestAction(admin);
        var replaced = await Read(await Save(owner.Client, id, version: 2, action: "Replace", image: TestImages.Png()));
        Assert.False(replaced.TryGetProperty("imageRejection", out _));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(photo + "/approve", new { version = 1 })).StatusCode);
        await Decide(admin, photo + "/approve", new { version = 3 });
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync(post)).StatusCode);
        var stale = await admin.PostAsJsonAsync($"{History}/{decision}/return-to-review", new { version = 4 });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        await Decide(admin, $"{History}/{await LatestAction(admin)}/return-to-review", new { version = 4 });
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync(post)).StatusCode);
    }

    [Fact]
    public async Task RemovingPendingPhotoResolvesReports_RestoringItStillRequiresReview()
    {
        var admin = await SignInAdmin();
        var owner = await TestMember.Register(factory);
        var follower = await TestMember.Register(factory);
        await Follow(follower, owner);
        var created = await Read(await Save(owner.Client, image: TestImages.Png()), HttpStatusCode.Created);
        var id = created.GetProperty("id").GetInt32();
        var url = $"/api/posts/{id}";
        await Decide(follower.Client, url + "/reports", new { reason = "Spam" });

        var invalid = await admin.PostAsJsonAsync($"{Images}/{id}/remove", new { version = 1, reason = "Other" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await Decide(admin, $"{Images}/{id}/remove", new { version = 1, reason = "Spam" });
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Reports}/posts/{id}")).StatusCode);

        await Decide(admin, $"{History}/{await LatestAction(admin)}/restore");
        var restored = await Read(await owner.Client.GetAsync(url));
        Assert.Equal("Pending", restored.GetProperty("imageReviewStatus").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync(url + "/image")).StatusCode);
    }

    // Grouped reports

    [Fact]
    public async Task OldestFirstQueues_PageTiedItemsWithoutSplittingReportGroups()
    {
        var admin = await SignInAdmin();
        var owner = await TestMember.Register(factory);
        var reporter = await TestMember.Register(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Put these items before earlier test runs and give them the same time across the page boundary.
        var posts = Enumerable.Range(1, 21).Select(i => new Post
        {
            AuthorId = owner.Id, Visibility = VisibilityLevel.Public, ImageKey = $"test-{i}.webp",
            ImageReviewStatus = ImageReviewStatus.Pending, CreatedAt = DateTimeOffset.UnixEpoch,
        }).ToArray();
        db.Posts.AddRange(posts);
        await db.SaveChangesAsync();
        db.Reports.AddRange(posts.Select(p => new Report
        {
            ReporterId = reporter.Id, PostId = p.Id, Reason = ModerationReason.Spam, CreatedAt = p.CreatedAt,
        }));
        await db.SaveChangesAsync();
        await SeedReports(db, 1, postId: posts[0].Id);
        try
        {
            foreach (var path in new[] { Images + "/pending", Reports })
            {
                var first = await Read(await admin.GetAsync(path));
                var items = first.GetProperty("items");
                Assert.Equal(20, items.GetArrayLength());
                Assert.Equal(posts[0].Id, items[0].GetProperty("id").GetInt32());
                if (path == Reports)
                {
                    Assert.Equal(2, items[0].GetProperty("openCount").GetInt32());
                    Assert.False(items[0].TryGetProperty("text", out _));
                }
                var next = await Read(await admin.GetAsync($"{path}?cursor={first.GetProperty("nextCursor")}"));
                Assert.Equal(posts[^1].Id, next.GetProperty("items")[0].GetProperty("id").GetInt32());
            }
        }
        finally
        {
            await db.Posts.Where(p => p.AuthorId == owner.Id).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task DismissalIsFinal_AndOnlyNewReportsCount()
    {
        var admin = await SignInAdmin();
        var owner = await TestMember.Register(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var post = TextPost(owner);
        post.ModerationStatus = ModerationStatus.AutoHidden;
        db.Posts.Add(post);
        await db.SaveChangesAsync();
        await SeedReports(db, ModerationRules.AutoHideThreshold, postId: post.Id);
        var target = $"{Reports}/posts/{post.Id}";
        var page = await Read(await admin.GetAsync(target));
        Assert.Equal(ModerationRules.AutoHideThreshold, page.GetProperty("items").GetArrayLength());
        Assert.Equal(post.Text, page.GetProperty("target").GetProperty("text").GetString());
        Assert.False(page.TryGetProperty("nextCursor", out _));
        Assert.False(page.GetProperty("items")[0].TryGetProperty("reporterId", out _));

        await Decide(admin, target + "/dismiss", new { version = 1 });
        var history = await Read(await admin.GetAsync(History));
        var dismissal = history.GetProperty("items")[0];
        Assert.Equal("Dismiss", dismissal.GetProperty("kind").GetString());
        Assert.Equal(JsonValueKind.Null, dismissal.GetProperty("reversal").ValueKind);
        var reopen = await admin.PostAsync($"{History}/{dismissal.GetProperty("id")}/reopen", null);
        Assert.Equal(HttpStatusCode.NotFound, reopen.StatusCode);
        var url = $"/api/posts/{post.Id}";
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync(url)).StatusCode);

        var another = await TestMember.Register(factory);
        await Decide(another.Client, url + "/reports", new { reason = "Spam" });
        var fresh = await Read(await admin.GetAsync(target));
        Assert.Single(fresh.GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task BanningACommenterAndRemovingTheirCommentAreIndependent()
    {
        var admin = await SignInAdmin();
        var owner = await TestMember.Register(factory);
        var member = await TestMember.Register(factory);
        var post = await Read(await Save(owner.Client), HttpStatusCode.Created);
        var comments = $"/api/posts/{post.GetProperty("id")}/comments";
        var created = await Read(await member.Client.PostAsJsonAsync(comments, new { body = "Spam" }), HttpStatusCode.Created);
        var id = created.GetProperty("comment").GetProperty("id").GetInt32();
        var reason = new { reason = "Spam" };
        await Decide(owner.Client, $"{comments}/{id}/reports", reason);

        var target = $"{Reports}/comments/{id}";
        var details = await Read(await admin.GetAsync(target));
        Assert.Equal("Spam", details.GetProperty("target").GetProperty("text").GetString());
        await Decide(admin, target + "/ban", reason);
        var ban = await LatestAction(admin);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.GetAsync(member.Profile)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.Client.GetAsync("/api/auth/me")).StatusCode);
        await Decide(admin, target + "/remove", reason);
        var removal = await LatestAction(admin);
        await Decide(admin, $"{History}/{ban}/unban");
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync(member.Profile)).StatusCode);
        Assert.Empty((await Read(await owner.Client.GetAsync(comments))).GetProperty("items").EnumerateArray());

        await Decide(admin, $"{History}/{removal}/restore");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"{History}/{removal}/restore", null)).StatusCode);
        Assert.Single((await Read(await owner.Client.GetAsync(comments))).GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(target)).StatusCode);
    }

    private async Task<HttpClient> SignInAdmin()
    {
        var admin = factory.CreateClient();
        var login = await admin.PostAsJsonAsync("/api/auth/login",
            new { email = TightLinesWebFactory.AdminEmail, password = TightLinesWebFactory.AdminPassword });
        login.EnsureSuccessStatusCode();
        return admin;
    }

    private static async Task Decide(HttpClient client, string path, object? body = null)
    {
        var result = body is null ? await client.PostAsync(path, null) : await client.PostAsJsonAsync(path, body);
        Assert.Equal(HttpStatusCode.NoContent, result.StatusCode);
    }

    private static async Task<int> LatestAction(HttpClient admin)
    {
        var page = await Read(await admin.GetAsync(History));
        var latest = page.GetProperty("items")[0];
        Assert.False(latest.TryGetProperty("reviewedImageKey", out _));
        return latest.GetProperty("id").GetInt32();
    }
}
