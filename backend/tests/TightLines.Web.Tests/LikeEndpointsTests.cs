using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TightLines.Core.Enums;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using static TightLines.Web.Tests.PostTestHelpers;

namespace TightLines.Web.Tests;

/// <summary>
/// Covers likes on posts and who may see the names behind them. Every like counts, but a name is shown only to
/// viewers who can open that member's full profile. PostEndpointsTests covers access to the post itself.
/// </summary>
[Collection(WebCollection.Name)]
public class LikeEndpointsTests(TightLinesWebFactory factory)
{
    // Liking and unliking

    [Fact]
    public async Task LikeAndUnlike_CanBeRepeated_WithoutChangingTheResultOrThePost()
    {
        var author = await TestMember.Register(factory);
        var alice = await TestMember.Register(factory);
        var bob = await TestMember.Register(factory);
        var post = TextPost(author);
        await Add(post);

        AssertLikeState(await Read(await alice.Client.PostAsync(LikeUrl(post), null)), likeCount: 1, likedByMe: true);
        AssertLikeState(await Read(await bob.Client.PostAsync(LikeUrl(post), null)), likeCount: 2, likedByMe: true);
        var firstLikedAt = await GetLikeTime(post, bob);

        // Repeating the like keeps the original row and time.
        AssertLikeState(await Read(await bob.Client.PostAsync(LikeUrl(post), null)), likeCount: 2, likedByMe: true);
        Assert.Equal(firstLikedAt, await GetLikeTime(post, bob));

        // Unliking removes only Bob's own like. Repeating it succeeds.
        AssertLikeState(await Read(await bob.Client.DeleteAsync(LikeUrl(post))), likeCount: 1, likedByMe: false);
        AssertLikeState(await Read(await bob.Client.DeleteAsync(LikeUrl(post))), likeCount: 1, likedByMe: false);

        var savedPost = await Read(await author.Client.GetAsync($"/api/posts/{post.Id}"));
        Assert.Equal(1, savedPost.GetProperty("version").GetInt32());
        Assert.Equal(JsonValueKind.Null, savedPost.GetProperty("updatedAt").ValueKind);
    }

    // Access

    [Fact]
    public async Task Guests_CanReadLikesButNotAddOrRemoveThem()
    {
        var author = await TestMember.Register(factory);
        var liker = await TestMember.Register(factory);
        var guest = factory.CreateClient();
        var post = TextPost(author);
        await Add(post);
        await Like(liker, post);

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsync(LikeUrl(post), null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.DeleteAsync(LikeUrl(post))).StatusCode);

        await AssertLikers(guest, post, anonymousCount: 0, liker);
    }

    [Fact]
    public async Task LosingAccessToThePost_ClosesItsLikes_UntilAccessReturns()
    {
        var author = await TestMember.Register(factory);
        var follower = await TestMember.Register(factory);
        await Follow(follower, author);
        var post = TextPost(author, VisibilityLevel.Followers);
        await Add(post);
        await Like(follower, post);

        // An earlier like gives no access once the relationship ends.
        (await follower.Client.DeleteAsync(author.Follow)).EnsureSuccessStatusCode();
        await Read(await follower.Client.PostAsync(LikeUrl(post), null), HttpStatusCode.NotFound);
        await Read(await follower.Client.DeleteAsync(LikeUrl(post)), HttpStatusCode.NotFound);
        await Read(await follower.Client.GetAsync(LikesUrl(post)), HttpStatusCode.NotFound);

        // The like is still there for the author, and for the follower after following again.
        await AssertLikers(author.Client, post, anonymousCount: 0, follower);
        await Follow(follower, author);
        await AssertLikers(follower.Client, post, anonymousCount: 0, follower);
    }

    // Names and anonymous likes

    [Fact]
    public async Task LikerNames_FollowEachProfilesAudience()
    {
        var author = await TestMember.Register(factory);
        var publicLiker = await TestMember.Register(factory);
        var followersLiker = await TestMember.Register(factory);
        var friendsLiker = await TestMember.Register(factory);
        var privateLiker = await TestMember.Register(factory);
        await followersLiker.SetVisibility("Followers");
        await friendsLiker.SetVisibility("Friends");
        TestMember[] likers = [publicLiker, followersLiker, friendsLiker, privateLiker];

        var guest = factory.CreateClient();
        var stranger = await TestMember.Register(factory);
        var follower = await TestMember.Register(factory);
        var friend = await TestMember.Register(factory);
        var pendingFriend = await TestMember.Register(factory);
        foreach (var liker in likers)
        {
            await Follow(follower, liker);
            await BecomeFriends(friend, liker);
            await RequestFriendship(pendingFriend, liker);
            // Only following the liker counts. Being followed by them does not.
            await Follow(liker, stranger);
        }
        // Private profiles accept no new followers, so this one closes after the others have followed it.
        await privateLiker.SetVisibility("Private");

        var post = TextPost(author);
        await Add(post);
        foreach (var liker in likers)
        {
            await Like(liker, post);
        }

        await AssertLikers(guest, post, anonymousCount: 3, publicLiker);
        await AssertLikers(stranger.Client, post, anonymousCount: 3, publicLiker);
        await AssertLikers(pendingFriend.Client, post, anonymousCount: 3, publicLiker);
        await AssertLikers(follower.Client, post, anonymousCount: 2, followersLiker, publicLiker);
        await AssertLikers(friend.Client, post, anonymousCount: 1, friendsLiker, followersLiker, publicLiker);
        // The post author gets no extra access, but members always see their own like.
        await AssertLikers(author.Client, post, anonymousCount: 3, publicLiker);
        await AssertLikers(privateLiker.Client, post, anonymousCount: 2, privateLiker, publicLiker);
    }

    [Fact]
    public async Task Block_HidesTheLikersNameInBothDirections_ButKeepsTheCount()
    {
        var author = await TestMember.Register(factory);
        var liker = await TestMember.Register(factory);
        var blockedByLiker = await TestMember.Register(factory);
        var blockedTheLiker = await TestMember.Register(factory);
        var stranger = await TestMember.Register(factory);
        var post = TextPost(author);
        await Add(post);
        await Like(liker, post);

        await Block(liker, blockedByLiker);
        await Block(blockedTheLiker, liker);

        await AssertLikers(blockedByLiker.Client, post, anonymousCount: 1);
        await AssertLikers(blockedTheLiker.Client, post, anonymousCount: 1);
        await AssertLikers(stranger.Client, post, anonymousCount: 0, liker);

        // A block with the post author also leaves the like in place.
        await Block(liker, author);
        await AssertLikers(author.Client, post, anonymousCount: 1);
        await AssertLikers(stranger.Client, post, anonymousCount: 0, liker);
    }

    // Paging

    [Fact]
    public async Task Paging_SkipsHiddenLikers_AndCountsThemTheSameOnEveryPage()
    {
        var author = await TestMember.Register(factory);
        var guest = factory.CreateClient();
        var post = TextPost(author);

        // 25 likes, of which 22 have a visible name. Two hidden likes surround the end of the first page of names.
        int[] hiddenPositions = [0, 20, 22];
        var likers = Enumerable.Range(0, 25).Select(i => new AppUser
        {
            UserName = $"l{Guid.NewGuid():N}"[..13],
            DisplayName = $"Liker {i}",
            ProfileVisibility = hiddenPositions.Contains(i) ? VisibilityLevel.Private : VisibilityLevel.Public,
        }).ToArray();
        await Add([post, .. likers]);
        // Every four likes share a time, so the twentieth and twenty-first visible likes tie across the page boundary.
        var newest = DateTimeOffset.UtcNow;
        var likes = likers.Select((liker, i) => new Like
        {
            PostId = post.Id,
            UserId = liker.Id,
            CreatedAt = newest.AddMicroseconds(-(i / 4)),
        }).ToArray();
        await Add([.. likes]);
        var hiddenIds = hiddenPositions.Select(i => likers[i].Id).ToArray();
        var expectedIds = likes
            .OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.UserId)
            .Select(l => l.UserId).Where(id => !hiddenIds.Contains(id)).ToArray();

        var firstPage = await Read(await guest.GetAsync(LikesUrl(post)));
        Assert.Equal(expectedIds[..20], LikerIds(firstPage));
        Assert.Equal(25, firstPage.GetProperty("likeCount").GetInt32());
        // The two names on the next page are not anonymous.
        Assert.Equal(3, firstPage.GetProperty("anonymousCount").GetInt32());

        var nextPageUrl = $"{LikesUrl(post)}?cursor={firstPage.GetProperty("nextCursor").GetString()}";
        var secondPage = await Read(await guest.GetAsync(nextPageUrl));
        Assert.Equal(expectedIds[20..], LikerIds(secondPage));
        Assert.Equal(25, secondPage.GetProperty("likeCount").GetInt32());
        Assert.Equal(3, secondPage.GetProperty("anonymousCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, secondPage.GetProperty("nextCursor").ValueKind);

        // An old cursor gives no access after the author makes the post private.
        await Read(await Save(author.Client, post.Id, "Private", version: 1, action: "Keep"));
        await Read(await guest.GetAsync(nextPageUrl), HttpStatusCode.NotFound);
    }

    // Reading likes

    private static string LikeUrl(Post post) => $"/api/posts/{post.Id}/like";
    private static string LikesUrl(Post post) => $"/api/posts/{post.Id}/likes";

    private static void AssertLikeState(JsonElement state, int likeCount, bool likedByMe)
    {
        Assert.Equal(likeCount, state.GetProperty("likeCount").GetInt32());
        Assert.Equal(likedByMe, state.GetProperty("likedByMe").GetBoolean());
    }

    /// <summary>Checks the complete list, newest like first. All other likes must be anonymous.</summary>
    private static async Task AssertLikers(HttpClient viewer, Post post, int anonymousCount,
        params TestMember[] expected)
    {
        var page = await Read(await viewer.GetAsync(LikesUrl(post)));
        Assert.Equal(expected.Select(m => m.Id), LikerIds(page));
        Assert.Equal(anonymousCount, page.GetProperty("anonymousCount").GetInt32());
        Assert.Equal(expected.Length + anonymousCount, page.GetProperty("likeCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, page.GetProperty("nextCursor").ValueKind);
    }

    private static int[] LikerIds(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(liker => liker.GetProperty("id").GetInt32()).ToArray();

    // Test data

    private static async Task Like(TestMember member, Post post) =>
        (await member.Client.PostAsync(LikeUrl(post), null)).EnsureSuccessStatusCode();

    private async Task Add(params object[] rows)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddRange(rows);
        await db.SaveChangesAsync();
    }

    private async Task<DateTimeOffset> GetLikeTime(Post post, TestMember member)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Likes.Where(l => l.PostId == post.Id && l.UserId == member.Id)
            .Select(l => l.CreatedAt).SingleAsync();
    }
}
