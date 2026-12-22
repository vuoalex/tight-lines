using System.Buffers.Text;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TightLines.Core.Enums;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using static TightLines.Web.Tests.PostTestHelpers;

namespace TightLines.Web.Tests;

/// <summary>
/// Covers what each list adds to the shared visibility query. PostEndpointsTests checks that query for every audience.
/// </summary>
/// <remarks>
/// The test database keeps posts from earlier runs. A new member's feed and profile contain only posts from the test,
/// so those are compared in full. In the gallery, a test's own posts are the newest and start on the first page.
/// </remarks>
[Collection(WebCollection.Name)]
public class FeedEndpointsTests(TightLinesWebFactory factory)
{
    private const string Gallery = "/api/gallery";
    private const string Feed = "/api/feed";

    // Gallery

    [Fact]
    public async Task Gallery_ShowsOnlyApprovedPublicPhotos()
    {
        var author = await TestMember.Register(factory);
        var friend = await TestMember.Register(factory);
        var guest = factory.CreateClient();
        await BecomeFriends(author, friend);

        var approvedPhoto = Photo(author, ImageReviewStatus.Approved);
        var pendingPhoto = Photo(author, ImageReviewStatus.Pending);
        var rejectedPhoto = Photo(author, ImageReviewStatus.Rejected);
        var friendsPhoto = Photo(author, ImageReviewStatus.NotRequired);
        friendsPhoto.Visibility = VisibilityLevel.Friends;
        var textPost = TextPost(author);
        var autoHiddenPhoto = Photo(author, ImageReviewStatus.Approved);
        autoHiddenPhoto.ModerationStatus = ModerationStatus.AutoHidden;
        var removedPhoto = Photo(author, ImageReviewStatus.Approved);
        removedPhoto.ModerationStatus = ModerationStatus.Removed;
        await AddPosts(
            approvedPhoto, pendingPhoto, rejectedPhoto, friendsPhoto, textPost, autoHiddenPhoto, removedPhoto);

        // The author and the friend can open more of these posts than a guest, but the gallery is the same for all.
        foreach (var viewer in new[] { guest, author.Client, friend.Client })
        {
            var (postIds, _) = await GetPage(viewer, Gallery);

            Assert.Contains(approvedPhoto.Id, postIds);
            Assert.DoesNotContain(pendingPhoto.Id, postIds);
            Assert.DoesNotContain(rejectedPhoto.Id, postIds);
            Assert.DoesNotContain(friendsPhoto.Id, postIds);
            Assert.DoesNotContain(textPost.Id, postIds);
            Assert.DoesNotContain(autoHiddenPhoto.Id, postIds);
            Assert.DoesNotContain(removedPhoto.Id, postIds);
        }
    }

    [Fact]
    public async Task Gallery_HidesPhotos_AfterABlockInEitherDirection()
    {
        var author = await TestMember.Register(factory);
        var blockedByAuthor = await TestMember.Register(factory);
        var blockedTheAuthor = await TestMember.Register(factory);
        var stranger = await TestMember.Register(factory);
        await Block(author, blockedByAuthor);
        await Block(blockedTheAuthor, author);
        var photo = Photo(author, ImageReviewStatus.Approved);
        await AddPosts(photo);

        var (seenByStranger, _) = await GetPage(stranger.Client, Gallery);
        var (seenByBlockedMember, _) = await GetPage(blockedByAuthor.Client, Gallery);
        var (seenByBlockingMember, _) = await GetPage(blockedTheAuthor.Client, Gallery);

        Assert.Contains(photo.Id, seenByStranger);
        Assert.DoesNotContain(photo.Id, seenByBlockedMember);
        Assert.DoesNotContain(photo.Id, seenByBlockingMember);
    }

    [Fact]
    public async Task Gallery_DropsAnApprovedPhoto_WhenItIsReplacedOrRemoved()
    {
        var author = await TestMember.Register(factory);
        var guest = factory.CreateClient();
        var png = TestImages.Png();

        // Version 1: created, awaiting review.
        var created = await Read(await Save(author.Client, image: png, alt: "A trout"), HttpStatusCode.Created);
        var postId = created.GetProperty("id").GetInt32();
        Assert.Equal(1, created.GetProperty("version").GetInt32());
        Assert.DoesNotContain(postId, (await GetPage(guest, Gallery)).PostIds);

        // Version 2: approved.
        await ApprovePhoto(postId);
        Assert.Contains(postId, (await GetPage(guest, Gallery)).PostIds);

        // Version 3: replaced, awaiting a new review.
        var replaced = await Read(
            await Save(author.Client, postId, version: 2, action: "Replace", image: png, alt: "A pike"));
        Assert.Equal(3, replaced.GetProperty("version").GetInt32());
        Assert.DoesNotContain(postId, (await GetPage(guest, Gallery)).PostIds);

        // Version 4: replacement approved.
        await ApprovePhoto(postId);
        Assert.Contains(postId, (await GetPage(guest, Gallery)).PostIds);

        // Version 5: photo removed. The text stays public, but only outside the gallery.
        var removed = await Read(await Save(author.Client, postId, version: 4, action: "Remove"));
        Assert.Equal(5, removed.GetProperty("version").GetInt32());
        Assert.DoesNotContain(postId, (await GetPage(guest, Gallery)).PostIds);
        await Read(await guest.GetAsync($"/api/posts/{postId}"));
    }

    // Personal feed

    [Fact]
    public async Task Feed_RequiresSignIn()
    {
        var guest = factory.CreateClient();

        var response = await guest.GetAsync(Feed);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Feed_ShowsPostsByFollowedMembersAndFriendsOnly()
    {
        var viewer = await TestMember.Register(factory);
        var followed = await TestMember.Register(factory);
        var friend = await TestMember.Register(factory);
        var followedFriend = await TestMember.Register(factory);
        var pendingFriend = await TestMember.Register(factory);
        var stranger = await TestMember.Register(factory);
        await Follow(viewer, followed);
        await BecomeFriends(viewer, friend);
        await Follow(viewer, followedFriend);
        await BecomeFriends(viewer, followedFriend);
        await RequestFriendship(viewer, pendingFriend);

        var followedPost = TextPost(followed);
        var friendPost = TextPost(friend);
        var followedFriendPost = TextPost(followedFriend);
        var pendingFriendPost = TextPost(pendingFriend);
        var strangerPost = TextPost(stranger);
        var ownPost = TextPost(viewer);
        await AddPosts(followedPost, friendPost, followedFriendPost, pendingFriendPost, strangerPost, ownPost);

        await AssertExactPosts(viewer.Client, Feed, followedPost, friendPost, followedFriendPost);
    }

    [Fact]
    public async Task Feed_DropsPosts_WhenTheRelationshipEnds()
    {
        var viewer = await TestMember.Register(factory);
        var followed = await TestMember.Register(factory);
        var friend = await TestMember.Register(factory);
        var followedFriend = await TestMember.Register(factory);
        await Follow(viewer, followed);
        await BecomeFriends(viewer, friend);
        await Follow(viewer, followedFriend);
        await BecomeFriends(viewer, followedFriend);

        var followedPost = TextPost(followed);
        var friendPost = TextPost(friend);
        var followedFriendPost = TextPost(followedFriend);
        await AddPosts(followedPost, friendPost, followedFriendPost);
        await AssertExactPosts(viewer.Client, Feed, followedPost, friendPost, followedFriendPost);

        (await viewer.Client.DeleteAsync(followed.Follow)).EnsureSuccessStatusCode();
        await AssertExactPosts(viewer.Client, Feed, friendPost, followedFriendPost);

        (await viewer.Client.DeleteAsync(friend.Friend + "?action=unfriend")).EnsureSuccessStatusCode();
        await AssertExactPosts(viewer.Client, Feed, followedFriendPost);

        // The friendship alone is enough to keep the post.
        (await viewer.Client.DeleteAsync(followedFriend.Follow)).EnsureSuccessStatusCode();
        await AssertExactPosts(viewer.Client, Feed, followedFriendPost);

        await Block(followedFriend, viewer);
        Assert.Empty((await GetPage(viewer.Client, Feed)).PostIds);
    }

    // Profile posts

    [Fact]
    public async Task ProfilePosts_RequireAccessToTheProfileAndToEachPost()
    {
        var author = await TestMember.Register(factory);
        var friend = await TestMember.Register(factory);
        var follower = await TestMember.Register(factory);
        var stranger = await TestMember.Register(factory);
        await author.SetVisibility("Followers");
        await BecomeFriends(author, friend);
        await Follow(follower, author);

        var privatePost = TextPost(author, VisibilityLevel.Private);
        var friendsPost = TextPost(author, VisibilityLevel.Friends);
        var followersPost = TextPost(author, VisibilityLevel.Followers);
        var publicPost = TextPost(author);
        var pendingPhoto = Photo(author, ImageReviewStatus.Pending);
        var rejectedPhoto = Photo(author, ImageReviewStatus.Rejected);
        var removedPost = TextPost(author);
        removedPost.ModerationStatus = ModerationStatus.Removed;
        await AddPosts(privatePost, friendsPost, followersPost, publicPost, pendingPhoto, rejectedPhoto, removedPost);

        // Access to the profile does not reveal every post on it.
        await AssertExactPosts(author.Client, author.ProfilePosts,
            privatePost, friendsPost, followersPost, publicPost, pendingPhoto, rejectedPhoto);
        await AssertExactPosts(friend.Client, author.ProfilePosts,
            friendsPost, followersPost, publicPost, pendingPhoto, rejectedPhoto);
        await AssertExactPosts(follower.Client, author.ProfilePosts,
            followersPost, publicPost, pendingPhoto, rejectedPhoto);

        // Access to a post does not open the list on a restricted profile.
        await Read(await stranger.Client.GetAsync($"/api/posts/{publicPost.Id}"));
        await Read(await stranger.Client.GetAsync(author.ProfilePosts), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AuthorGoesPrivate_ProfileListClosesButTheFollowersFeedRemains()
    {
        var author = await TestMember.Register(factory);
        var follower = await TestMember.Register(factory);
        var guest = factory.CreateClient();
        await Follow(follower, author);
        var friendsPost = TextPost(author, VisibilityLevel.Friends);
        var followersPost = TextPost(author, VisibilityLevel.Followers);
        var approvedPhoto = Photo(author, ImageReviewStatus.Approved);
        var pendingPhoto = Photo(author, ImageReviewStatus.Pending);
        await AddPosts(friendsPost, followersPost, approvedPhoto, pendingPhoto);
        await AssertExactPosts(guest, author.ProfilePosts, approvedPhoto);
        await AssertExactPosts(follower.Client, author.ProfilePosts, followersPost, approvedPhoto, pendingPhoto);
        await AssertExactPosts(follower.Client, Feed, followersPost, approvedPhoto, pendingPhoto);

        await author.SetVisibility("Private");

        await Read(await guest.GetAsync(author.ProfilePosts), HttpStatusCode.NotFound);
        await Read(await follower.Client.GetAsync(author.ProfilePosts), HttpStatusCode.NotFound);
        // Until it is approved, a photo also needs the profile's audience, so the pending one disappears.
        await AssertExactPosts(follower.Client, Feed, followersPost, approvedPhoto);
        Assert.Contains(approvedPhoto.Id, (await GetPage(guest, Gallery)).PostIds);
    }

    [Fact]
    public async Task ProfilePosts_GiveTheSameNotFound_ForUnknownRestrictedAndBlockedProfiles()
    {
        var privateAuthor = await TestMember.Register(factory);
        var publicAuthor = await TestMember.Register(factory);
        var blockedByAuthor = await TestMember.Register(factory);
        var blockedTheAuthor = await TestMember.Register(factory);
        var stranger = await TestMember.Register(factory);
        await privateAuthor.SetVisibility("Private");
        await Block(publicAuthor, blockedByAuthor);
        await Block(blockedTheAuthor, publicAuthor);

        HttpResponseMessage[] responses =
        [
            await stranger.Client.GetAsync("/api/profiles/no-such-angler/posts"),
            await stranger.Client.GetAsync(privateAuthor.ProfilePosts),
            await blockedByAuthor.Client.GetAsync(publicAuthor.ProfilePosts),
            await blockedTheAuthor.Client.GetAsync(publicAuthor.ProfilePosts),
        ];

        foreach (var response in responses)
        {
            var problem = await Read(response, HttpStatusCode.NotFound);
            Assert.Equal("Profile not found.", problem.GetProperty("title").GetString());
            Assert.False(problem.TryGetProperty("detail", out _));
        }
    }

    // Response fields

    [Fact]
    public async Task Lists_ShowTheAvatarToEveryone_ButOwnerFieldsOnlyToTheOwner()
    {
        var owner = await TestMember.Register(factory);
        var follower = await TestMember.Register(factory);
        await Follow(follower, owner);
        await SetAvatar(owner);
        var photo = Photo(owner, ImageReviewStatus.Approved);
        await AddPosts(photo);

        // Each list passes on its own viewer, and the gallery filters as a guest. Check them all.
        foreach (var list in new[] { Gallery, owner.ProfilePosts })
        {
            var post = await GetNewestPost(owner.Client, list);
            Assert.Equal(photo.Id, post.GetProperty("id").GetInt32());
            Assert.True(post.GetProperty("isOwner").GetBoolean());
            Assert.Equal(1, post.GetProperty("version").GetInt32());
            Assert.Equal("Approved", post.GetProperty("imageReviewStatus").GetString());
        }

        foreach (var list in new[] { Gallery, owner.ProfilePosts, Feed })
        {
            var post = await GetNewestPost(follower.Client, list);
            Assert.Equal(photo.Id, post.GetProperty("id").GetInt32());
            Assert.Equal(owner.Avatar, post.GetProperty("author").GetProperty("avatarUrl").GetString());
            Assert.False(post.GetProperty("isOwner").GetBoolean());
            Assert.False(post.TryGetProperty("version", out _));
            Assert.False(post.TryGetProperty("imageReviewStatus", out _));
        }

        var details = await Read(await follower.Client.GetAsync($"/api/posts/{photo.Id}"));
        Assert.Equal(owner.Avatar, details.GetProperty("author").GetProperty("avatarUrl").GetString());
    }

    // Paging

    [Fact]
    public async Task Paging_NeverRepeatsOrSkipsPosts_WhenTimesTieAndPostsChange()
    {
        var author = await TestMember.Register(factory);
        var guest = factory.CreateClient();

        // Every three photos share a timestamp, so the tenth and eleventh photo tie across the first page boundary.
        // The text posts in between must not take up space on a gallery page.
        var newest = DateTimeOffset.UtcNow;
        var photos = new List<Post>();
        var textPosts = new List<Post>();
        for (var i = 0; i < 25; i++)
        {
            var photo = Photo(author, ImageReviewStatus.Approved);
            photo.CreatedAt = newest.AddMicroseconds(-(i / 3));
            photos.Add(photo);

            var textPost = TextPost(author);
            textPost.CreatedAt = photo.CreatedAt;
            textPosts.Add(textPost);
        }
        await AddPosts([.. photos, .. textPosts]);
        var expectedIds = photos
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
            .Select(p => p.Id).ToArray();

        var firstPage = await GetPage(guest, Gallery);
        Assert.Equal(expectedIds[..10], firstPage.PostIds);

        // Delete the post that the cursor points to and publish a new one before asking for the next page.
        var lastOnFirstPage = expectedIds[9];
        (await author.Client.DeleteAsync($"/api/posts/{lastOnFirstPage}?version=1")).EnsureSuccessStatusCode();
        await AddPosts(Photo(author, ImageReviewStatus.Approved));

        var secondPage = await GetPage(guest, $"{Gallery}?cursor={firstPage.NextCursor}");
        Assert.Equal(expectedIds[10..20], secondPage.PostIds);

        // Older posts from other tests may follow the last five.
        var thirdPage = await GetPage(guest, $"{Gallery}?cursor={secondPage.NextCursor}");
        Assert.Equal(expectedIds[20..], thirdPage.PostIds[..5]);
    }

    [Fact]
    public async Task Paging_EndsWithoutACursor_EvenWhenTheLastPageIsFull()
    {
        var author = await TestMember.Register(factory);
        var posts = Enumerable.Range(0, 20).Select(_ => TextPost(author)).ToArray();
        await AddPosts(posts);

        var firstPage = await GetPage(author.Client, author.ProfilePosts);
        var secondPage = await GetPage(author.Client, $"{author.ProfilePosts}?cursor={firstPage.NextCursor}");

        Assert.Equal(10, firstPage.PostIds.Length);
        Assert.Equal(10, secondPage.PostIds.Length);
        Assert.Equal(posts.Select(p => p.Id).Order(), firstPage.PostIds.Concat(secondPage.PostIds).Order());
        Assert.Null(secondPage.NextCursor);
    }

    [Fact]
    public async Task OldCursor_RevealsNothing_AfterLosingAccess()
    {
        var author = await TestMember.Register(factory);
        var follower = await TestMember.Register(factory);
        await author.SetVisibility("Followers");
        await Follow(follower, author);
        await AddPosts([.. Enumerable.Range(0, 12).Select(_ => TextPost(author, VisibilityLevel.Followers))]);
        var feedPage = await GetPage(follower.Client, Feed);
        var profilePage = await GetPage(follower.Client, author.ProfilePosts);
        var nextFeedPage = $"{Feed}?cursor={feedPage.NextCursor}";
        var nextProfilePage = $"{author.ProfilePosts}?cursor={profilePage.NextCursor}";
        Assert.Equal(2, (await GetPage(follower.Client, nextFeedPage)).PostIds.Length);
        Assert.Equal(2, (await GetPage(follower.Client, nextProfilePage)).PostIds.Length);

        (await follower.Client.DeleteAsync(author.Follow)).EnsureSuccessStatusCode();

        var (postIds, nextCursor) = await GetPage(follower.Client, nextFeedPage);
        Assert.Empty(postIds);
        Assert.Null(nextCursor);
        await Read(await follower.Client.GetAsync(nextProfilePage), HttpStatusCode.NotFound);
    }

    // All lists read the cursor in the same method, so the gallery stands in for the others.
    [Fact]
    public async Task Cursor_WithInvalidBase64_ReturnsAFieldError()
    {
        var guest = factory.CreateClient();

        var problem = await Read(await guest.GetAsync($"{Gallery}?cursor=not-base64!"), HttpStatusCode.BadRequest);

        Assert.True(problem.GetProperty("errors").TryGetProperty("cursor", out _));
    }

    [Theory]
    [InlineData("639000000000000000")]    // No ID
    [InlineData("639000000000000000:0")]  // IDs start at 1
    [InlineData("3155378976000000000:1")] // One tick after the last date .NET supports
    public async Task Cursor_WithInvalidPosition_ReturnsAFieldError(string position)
    {
        var guest = factory.CreateClient();
        var cursor = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(position));

        var problem = await Read(await guest.GetAsync($"{Gallery}?cursor={cursor}"), HttpStatusCode.BadRequest);

        Assert.True(problem.GetProperty("errors").TryGetProperty("cursor", out _));
    }

    // Reading lists

    private static async Task<(int[] PostIds, string? NextCursor)> GetPage(HttpClient client, string url)
    {
        var page = await Read(await client.GetAsync(url));
        var postIds = page.GetProperty("items").EnumerateArray()
            .Select(post => post.GetProperty("id").GetInt32()).ToArray();
        return (postIds, page.GetProperty("nextCursor").GetString());
    }

    private static async Task<JsonElement> GetNewestPost(HttpClient client, string url)
    {
        var page = await Read(await client.GetAsync(url));
        return page.GetProperty("items")[0];
    }

    /// <summary>
    /// Fails on a missing, unexpected or duplicate post. Use it for feeds and profiles, not for the shared gallery.
    /// </summary>
    private static async Task AssertExactPosts(HttpClient client, string url, params Post[] expected)
    {
        var (postIds, nextCursor) = await GetPage(client, url);
        Assert.Equal(expected.Select(p => p.Id).Order(), postIds.Order());
        Assert.Null(nextCursor);
    }

    // Relationships

    private static async Task Follow(TestMember follower, TestMember followed) =>
        (await follower.Client.PostAsync(followed.Follow, null)).EnsureSuccessStatusCode();

    private static async Task RequestFriendship(TestMember requester, TestMember recipient) =>
        (await requester.Client.PostAsync(recipient.Friend, null)).EnsureSuccessStatusCode();

    private static async Task BecomeFriends(TestMember requester, TestMember recipient)
    {
        await RequestFriendship(requester, recipient);
        (await recipient.Client.PutAsync(requester.Friend, null)).EnsureSuccessStatusCode();
    }

    private static async Task Block(TestMember blocker, TestMember blocked) =>
        (await blocker.Client.PostAsync(blocked.Block, null)).EnsureSuccessStatusCode();

    // Test data. Posts go straight into the database because review and moderation have no endpoints yet.

    private static Post TextPost(TestMember author, VisibilityLevel visibility = VisibilityLevel.Public) => new()
    {
        AuthorId = author.Id,
        Text = "A catch",
        Visibility = visibility,
    };

    private static Post Photo(TestMember author, ImageReviewStatus reviewStatus) => new()
    {
        AuthorId = author.Id,
        Text = "A catch",
        Visibility = VisibilityLevel.Public,
        ImageReviewStatus = reviewStatus,
        // The lists return a link without opening the file, so no file is needed.
        ImageKey = $"{Guid.NewGuid():N}.webp",
        ImageAltText = "A trout",
    };

    private async Task AddPosts(params Post[] posts)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Posts.AddRange(posts);
        await db.SaveChangesAsync();
    }

    // A review decision increments the version, as described in 04-posts.md.
    private async Task ApprovePhoto(int postId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var post = await db.Posts.SingleAsync(p => p.Id == postId);
        post.ImageReviewStatus = ImageReviewStatus.Approved;
        post.Version++;
        await db.SaveChangesAsync();
    }

    private async Task SetAvatar(TestMember member)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.SingleAsync(u => u.Id == member.Id);
        user.AvatarKey = "avatar.webp";
        await db.SaveChangesAsync();
    }
}
