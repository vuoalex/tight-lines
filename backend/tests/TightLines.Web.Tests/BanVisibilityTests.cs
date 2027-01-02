using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TightLines.Web.Data;
using static TightLines.Web.Tests.PostTestHelpers;

namespace TightLines.Web.Tests;

[Collection(WebCollection.Name)]
public class BanVisibilityTests(TightLinesWebFactory factory)
{
    [Fact]
    public async Task BanHidesContributionsAndStopsWritesFromAnExistingSession()
    {
        var alice = await TestMember.Register(factory);
        var bob = await TestMember.Register(factory);
        await Follow(bob, alice);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var alicePost = TextPost(alice);
        var bobPost = TextPost(bob);
        db.Posts.AddRange(alicePost, bobPost);
        await db.SaveChangesAsync();

        // Alice also appears on Bob's post. Her like must disappear even from anonymous totals.
        var url = $"/api/posts/{bobPost.Id}";
        (await alice.Client.PostAsync(url + "/like", null)).EnsureSuccessStatusCode();
        (await alice.Client.PostAsJsonAsync(url + "/comments", new { body = "Nice!" })).EnsureSuccessStatusCode();
        var account = await db.Users.SingleAsync(u => u.Id == alice.Id);
        account.IsBanned = true;
        await db.SaveChangesAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await bob.Client.GetAsync(alice.Profile)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.Client.GetAsync($"/api/posts/{alicePost.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.Client.PostAsync(alice.Block, null)).StatusCode);
        var hidden = await Read(await bob.Client.GetAsync(url));
        Assert.Equal(0, hidden.GetProperty("commentCount").GetInt32());
        Assert.Equal(0, hidden.GetProperty("likeCount").GetInt32());
        var likes = await Read(await bob.Client.GetAsync(url + "/likes"));
        Assert.Equal(0, likes.GetProperty("anonymousCount").GetInt32());
        Assert.Empty(likes.GetProperty("items").EnumerateArray());

        var write = await alice.Client.PostAsJsonAsync(url + "/reports", new { reason = "Spam" });
        Assert.Equal(HttpStatusCode.Unauthorized, write.StatusCode);
        var login = await factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new { email = $"{alice.Handle}@tightlines.test", password = "fishing-1" });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);

        // Unbanning restores existing interactions and the follow without recreating rows.
        account.IsBanned = false;
        await db.SaveChangesAsync();
        var restored = await Read(await bob.Client.GetAsync(url));
        Assert.Equal(1, restored.GetProperty("commentCount").GetInt32());
        Assert.Equal(1, restored.GetProperty("likeCount").GetInt32());
        var feed = await Read(await bob.Client.GetAsync("/api/feed"));
        Assert.Equal(alicePost.Id, Assert.Single(feed.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());
    }
}
