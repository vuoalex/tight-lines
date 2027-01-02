using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using SixLabors.ImageSharp;
using TightLines.Core.Enums;
using TightLines.Core.Posts;
using TightLines.Core.Visibility;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using TightLines.Web.Services;
using static TightLines.Web.Tests.PostTestHelpers;

namespace TightLines.Web.Tests;

[Collection(WebCollection.Name)]
public class PostEndpointsTests(TightLinesWebFactory factory)
{
    private string[] Files() => Directory.Exists(factory.UploadsPath)
        ? Directory.GetFiles(factory.UploadsPath).Order().ToArray()
        : [];

    [Fact]
    public async Task TextPost_PreservesCatchDetails_AndPreventsStaleRepublicationOrDeletion()
    {
        var owner = await TestMember.Register(factory);
        var guest = factory.CreateClient();
        var other = await TestMember.Register(factory);
        var created = await Save(owner.Client, extra: form =>
        {
            form.Add(new StringContent(" Pike "), "species");
            form.Add(new StringContent("2.375"), "weight");
            form.Add(new StringContent("   "), "location");
            form.Add(new StringContent("2024-02-29"), "eventDate");
            form.Add(new StringContent(other.Id.ToString()), "authorId");
        });
        var post = await Read(created, HttpStatusCode.Created);
        var id = post.GetProperty("id").GetInt32();
        var url = $"/api/posts/{id}";
        Assert.Equal(url, created.Headers.Location?.OriginalString);
        Assert.Equal(1, post.GetProperty("version").GetInt32());
        Assert.Equal("NotRequired", post.GetProperty("imageReviewStatus").GetString());
        Assert.Equal(JsonValueKind.Null, post.GetProperty("updatedAt").ValueKind);

        var published = await Read(await guest.GetAsync(url));
        var author = published.GetProperty("author");
        Assert.Equal(owner.Id, author.GetProperty("id").GetInt32());
        Assert.Equal(JsonValueKind.Null, author.GetProperty("avatarUrl").ValueKind);
        Assert.Equal("A morning catch", published.GetProperty("text").GetString());
        Assert.Equal("Pike", published.GetProperty("species").GetString());
        Assert.Equal(2.375m, published.GetProperty("weight").GetDecimal());
        Assert.Equal("2024-02-29", published.GetProperty("eventDate").GetString());
        Assert.Equal(JsonValueKind.Null, published.GetProperty("location").ValueKind);
        Assert.False(published.TryGetProperty("version", out _));
        Assert.False(published.TryGetProperty("imageReviewStatus", out _));
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(url + "/image")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Save(other.Client, id, version: 1, action: "Keep")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.DeleteAsync(url + "?version=1")).StatusCode);

        var edited = await Read(await Save(owner.Client, id, "Private", 1, "Keep"));
        Assert.Equal(2, edited.GetProperty("version").GetInt32());
        Assert.Equal(published.GetProperty("createdAt").GetDateTimeOffset(), edited.GetProperty("createdAt").GetDateTimeOffset());
        Assert.NotEqual(JsonValueKind.Null, edited.GetProperty("updatedAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, edited.GetProperty("species").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, (await Save(owner.Client, id, version: 1, action: "Keep")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.Client.DeleteAsync(url + "?version=1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.DeleteAsync(url + "?version=2")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task PhotoPost_CanHaveDateAndLocationWithoutACatch()
    {
        var owner = await TestMember.Register(factory);
        var created = await Save(owner.Client, visibility: "Private", text: "Our last evening by the lake",
            image: TestImages.Png(), alt: "A campfire at sunset", extra: form =>
            {
                form.Add(new StringContent("2024-06-21"), "eventDate");
                form.Add(new StringContent("Lake Siljan"), "location");
            });
        var post = await Read(created, HttpStatusCode.Created);
        var url = $"/api/posts/{post.GetProperty("id").GetInt32()}";
        var saved = await Read(await owner.Client.GetAsync(url));

        Assert.Equal("2024-06-21", saved.GetProperty("eventDate").GetString());
        Assert.Equal("Lake Siljan", saved.GetProperty("location").GetString());
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("species").ValueKind);
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("weight").ValueKind);
        Assert.Equal("A campfire at sunset", saved.GetProperty("imageAltText").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.DeleteAsync(url + "?version=1")).StatusCode);
    }

    [Fact]
    public async Task PhotoOnlyPost_CanKeepOrReplaceThePhoto_ButRemovalRequiresText()
    {
        var owner = await TestMember.Register(factory);
        var photo = TestImages.Png();
        var created = await Save(owner.Client, text: "  ", image: photo);
        var post = await Read(created, HttpStatusCode.Created);
        var id = post.GetProperty("id").GetInt32();
        Assert.Equal("", post.GetProperty("text").GetString());
        Assert.Equal(JsonValueKind.Null, post.GetProperty("imageAltText").ValueKind);
        Assert.Equal("Pending", post.GetProperty("imageReviewStatus").GetString());

        var described = await Read(await Save(owner.Client, id, version: 1, action: "Keep", text: "", alt: "A campfire"));
        Assert.Equal("A campfire", described.GetProperty("imageAltText").GetString());
        await Read(await Save(owner.Client, id, version: 2, action: "Replace", text: "", image: photo, alt: "  "));

        // A failed removal leaves the saved photo and version intact.
        var removal = await Save(owner.Client, id, version: 3, action: "Remove", text: "  ");
        var problem = await Read(removal, HttpStatusCode.BadRequest);
        Assert.True(problem.GetProperty("errors").TryGetProperty("text", out _));
        var saved = await Read(await owner.Client.GetAsync($"/api/posts/{id}"));
        Assert.Equal("", saved.GetProperty("text").GetString());
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("imageAltText").ValueKind);
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync($"/api/posts/{id}/image")).StatusCode);

        var textOnly = await Read(await Save(owner.Client, id, version: 3, action: "Remove", text: "Camping"));
        Assert.Equal("Camping", textOnly.GetProperty("text").GetString());
        Assert.Equal(JsonValueKind.Null, textOnly.GetProperty("imageUrl").ValueKind);
        Assert.Equal(JsonValueKind.Null, textOnly.GetProperty("imageAltText").ValueKind);
    }

    [Fact]
    public async Task WritesRequireAuthenticationAndFormToken_EvenWithoutAPhoto()
    {
        var guest = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Save(guest, token: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Save(guest, 1, token: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.DeleteAsync("/api/posts/1?version=1")).StatusCode);

        var owner = await TestMember.Register(factory);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(owner.Client, token: false)).StatusCode);
        using var encoded = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["text"] = "A catch", ["visibility"] = "Public",
        });
        var csrf = await owner.Client.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery");
        encoded.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("requestToken").GetString());
        var wrongType = await owner.Client.PostAsync("/api/posts", encoded);
        Assert.Contains(wrongType.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.UnsupportedMediaType });

        var post = await Read(await Save(owner.Client), HttpStatusCode.Created);
        var id = post.GetProperty("id").GetInt32();
        var edit = await Save(owner.Client, id, "Private", 1, "Keep", token: false);
        Assert.Equal(HttpStatusCode.BadRequest, edit.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.DeleteAsync($"/api/posts/{id}")).StatusCode);
    }

    [Fact]
    public async Task InvalidFieldsAndPhotos_ReturnFieldErrorsWithoutPublishing()
    {
        var owner = await TestMember.Register(factory);
        var before = Files();
        var detailsOnly = await Save(owner.Client, text: "   ",
            extra: form => form.Add(new StringContent("Pike"), "species"));
        var empty = await Read(detailsOnly, HttpStatusCode.BadRequest);
        Assert.True(empty.GetProperty("errors").TryGetProperty("text", out _));

        var invalid = await Save(owner.Client, text: "   ", visibility: "3", image: TestImages.Png(), extra: form =>
        {
            form.Add(new StringContent("1.2345"), "weight");
            form.Add(new StringContent("2023-02-29"), "eventDate");
            form.Add(new StringContent(new string('x', 81)), "species");
            form.Add(new StringContent(new string('x', 121)), "location");
        });
        var errors = (await Read(invalid, HttpStatusCode.BadRequest)).GetProperty("errors");
        Assert.False(errors.TryGetProperty("text", out _));
        foreach (var field in new[] { "visibility", "weight", "eventDate", "species", "location" })
        {
            Assert.True(errors.TryGetProperty(field, out _), field);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await Save(owner.Client, text: new string('x', 2001))).StatusCode);
        var longAlt = await Save(owner.Client, image: TestImages.Png(), alt: new string('x', 251));
        Assert.Equal(HttpStatusCode.BadRequest, longAlt.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(owner.Client, alt: "No image")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(owner.Client, image: [1, 2], alt: "Corrupt")).StatusCode);
        var huge = await Save(owner.Client, image: new byte[ImageProcessor.MaxFileBytes + 1], alt: "Too large");
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, huge.StatusCode);
        var duplicate = await Save(owner.Client, image: TestImages.Png(), alt: "Two",
            extra: form => form.Add(new ByteArrayContent(TestImages.Png()), "image", "second.png"));
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Equal(before, Files());
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Posts.AnyAsync(p => p.AuthorId == owner.Id));
    }

    [Fact]
    public async Task PublicPhoto_ReviewAndProfileChangesAffectBothUrls_ReplacementRequiresNewApproval()
    {
        var owner = await TestMember.Register(factory);
        var follower = await TestMember.Register(factory);
        var guest = factory.CreateClient();
        (await follower.Client.PostAsync(owner.Follow, null)).EnsureSuccessStatusCode();
        var before = Files();
        var png = TestImages.Png();
        var created = await Read(await Save(owner.Client, image: png, alt: "A silver trout"), HttpStatusCode.Created);
        var id = created.GetProperty("id").GetInt32();
        var url = $"/api/posts/{id}";
        Assert.Equal(url + "/image", created.GetProperty("imageUrl").GetString());
        Assert.Equal("Pending", created.GetProperty("imageReviewStatus").GetString());
        var first = Assert.Single(Files().Except(before));
        await AssertAccess(follower.Client, id, true);
        await AssertAccess(guest, id, false);
        (await follower.Client.DeleteAsync(owner.Follow)).EnsureSuccessStatusCode();
        await AssertAccess(follower.Client, id, false);
        (await follower.Client.PostAsync(owner.Follow, null)).EnsureSuccessStatusCode();
        await owner.SetVisibility("Private");
        await AssertAccess(follower.Client, id, false);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var post = await db.Posts.SingleAsync(p => p.Id == id);
        Assert.Equal(VisibilityLevel.Public, post.Visibility);
        Assert.Equal(ImageReviewStatus.Pending, post.ImageReviewStatus);
        post.ImageReviewStatus = ImageReviewStatus.Approved;
        post.Version++;
        await db.SaveChangesAsync();
        await AssertAccess(guest, id, true);
        (await owner.Client.PostAsync(follower.Block, null)).EnsureSuccessStatusCode();
        await AssertAccess(follower.Client, id, false);

        // Clearing the description does not change approval for the same photo.
        var keep = await Read(await Save(owner.Client, id, version: 2, action: "Keep"));
        Assert.Equal(JsonValueKind.Null, keep.GetProperty("imageAltText").ValueKind);
        Assert.Equal("Approved", keep.GetProperty("imageReviewStatus").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(owner.Client, id, version: 3, action: "Replace")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(owner.Client, id, version: 3, action: "Remove", image: png)).StatusCode);
        Assert.True(File.Exists(first));
        var replaced = await Read(await Save(owner.Client, id, "Public", 3, "Replace", png, "Another trout"));
        Assert.Equal("Pending", replaced.GetProperty("imageReviewStatus").GetString());
        Assert.False(File.Exists(first));
        await AssertAccess(guest, id, false);
        await Read(await Save(owner.Client, id, version: 4, action: "Remove"));
        Assert.Equal(before, Files());
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.GetAsync(url + "/image")).StatusCode);

        await Read(await Save(owner.Client, id, "Private", 5, "Replace", png, "A pike"));
        Assert.Single(Files().Except(before));
        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.DeleteAsync(url + "?version=6")).StatusCode);
        Assert.Equal(before, Files());
    }

    [Fact]
    public async Task PostAndImageQueries_MatchCoreForEveryAudience()
    {
        var author = await TestMember.Register(factory);
        var friend = await TestMember.Register(factory);
        var follower = await TestMember.Register(factory);
        var followed = await TestMember.Register(factory);
        var pending = await TestMember.Register(factory);
        var blocked = await TestMember.Register(factory);
        var blocker = await TestMember.Register(factory);
        var stranger = await TestMember.Register(factory);
        var admin = factory.CreateClient();
        (await admin.PostAsJsonAsync("/api/auth/login", new
        {
            email = TightLinesWebFactory.AdminEmail, password = TightLinesWebFactory.AdminPassword,
        })).EnsureSuccessStatusCode();

        (await friend.Client.PostAsync(author.Friend, null)).EnsureSuccessStatusCode();
        (await author.Client.PutAsync(friend.Friend, null)).EnsureSuccessStatusCode();
        (await follower.Client.PostAsync(author.Follow, null)).EnsureSuccessStatusCode();
        (await author.Client.PostAsync(followed.Follow, null)).EnsureSuccessStatusCode();
        (await pending.Client.PostAsync(author.Friend, null)).EnsureSuccessStatusCode();
        (await author.Client.PostAsync(blocked.Block, null)).EnsureSuccessStatusCode();
        (await blocker.Client.PostAsync(author.Block, null)).EnsureSuccessStatusCode();

        (HttpClient Client, ViewerRelation Relation)[] viewers =
        [
            (author.Client, ViewerRelation.Owner),
            (friend.Client, new() { IsFriend = true }),
            (follower.Client, new() { IsFollower = true }),
            (followed.Client, default),
            (pending.Client, default),
            (stranger.Client, default),
            (blocked.Client, new() { IsBlocked = true }),
            (blocker.Client, new() { IsBlocked = true }),
            (admin, default),
            (factory.CreateClient(), ViewerRelation.Guest),
        ];

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var storage = scope.ServiceProvider.GetRequiredService<IImageStorageService>();
        var posts = new Post[]
        {
            new() { Visibility = VisibilityLevel.Private },
            new() { Visibility = VisibilityLevel.Friends },
            new() { Visibility = VisibilityLevel.Followers },
            new() { Visibility = VisibilityLevel.Public, ImageReviewStatus = ImageReviewStatus.Approved },
            new() { Visibility = VisibilityLevel.Public, ImageReviewStatus = ImageReviewStatus.Pending },
            new() { Visibility = VisibilityLevel.Public, ImageReviewStatus = ImageReviewStatus.Rejected },
            new() { Visibility = VisibilityLevel.Public, ImageReviewStatus = ImageReviewStatus.Approved,
                ModerationStatus = ModerationStatus.AutoHidden },
            new() { Visibility = VisibilityLevel.Public, ImageReviewStatus = ImageReviewStatus.Approved,
                ModerationStatus = ModerationStatus.Removed },
        };
        using var webp = new MemoryStream();
        using var photo = Image.Load(TestImages.Png());
        photo.SaveAsWebp(webp);
        foreach (var post in posts)
        {
            post.AuthorId = author.Id;
            post.Text = "Early morning";
            post.ImageAltText = "A trout";
            webp.Position = 0;
            post.ImageKey = await storage.SaveAsync(webp, ".webp");
        }
        var textPost = new Post { AuthorId = author.Id, Text = "Early morning", Visibility = VisibilityLevel.Public };
        db.Posts.AddRange(posts);
        db.Posts.Add(textPost);
        await db.SaveChangesAsync();

        foreach (var profile in Enum.GetValues<VisibilityLevel>())
        {
            await author.SetVisibility(profile.ToString());
            foreach (var post in posts)
            {
                // Only pending and rejected posts change audience when the author changes profile.
                if (profile != VisibilityLevel.Private &&
                    post.ImageReviewStatus is not (ImageReviewStatus.Pending or ImageReviewStatus.Rejected))
                {
                    continue;
                }
                foreach (var (client, relation) in viewers)
                {
                    var allowed = PostVisibilityRules.CanView(post.State, profile, relation);
                    await AssertAccess(client, post.Id, allowed);
                }
            }
        }

        // A Public text post needs no review, so only a block hides it.
        foreach (var (client, relation) in viewers)
        {
            using var response = await client.GetAsync($"/api/posts/{textPost.Id}");
            Assert.Equal(relation.IsBlocked ? HttpStatusCode.NotFound : HttpStatusCode.OK, response.StatusCode);
        }

        (await friend.Client.DeleteAsync(author.Friend + "?action=unfriend")).EnsureSuccessStatusCode();
        await AssertAccess(friend.Client, posts.Single(p => p.Visibility == VisibilityLevel.Friends).Id, false);

        var approved = posts.Single(p => p.ImageReviewStatus == ImageReviewStatus.Approved &&
                                         p.ModerationStatus == ModerationStatus.Active);
        await Read(await Save(author.Client, approved.Id, "Private", 1, "Keep", alt: "A trout"));
        await AssertAccess(stranger.Client, approved.Id, false);
        await storage.DeleteAsync(approved.ImageKey!);
        var missing = await author.Client.GetAsync($"/api/posts/{approved.Id}/image");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task DatabaseRejectsReplacement_OriginalPhotoRemainsAndNewFileIsRemoved()
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(new RejectReplacement()))));
        var owner = await TestMember.Register(host);
        var created = await Read(await Save(owner.Client, image: TestImages.Png(), alt: "Original"), HttpStatusCode.Created);
        var id = created.GetProperty("id").GetInt32();
        var before = Files();
        var failed = await Save(owner.Client, id, "Public", 1, "Replace", TestImages.Png(), "Replacement");
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.Equal(before, Files());
        var original = await Read(await owner.Client.GetAsync($"/api/posts/{id}"));
        Assert.Equal(1, original.GetProperty("version").GetInt32());
        Assert.Equal("Original", original.GetProperty("imageAltText").GetString());
        await AssertAccess(owner.Client, id, true);
    }

    private sealed class RejectReplacement : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            // Exercise an actual PostgreSQL constraint after the new file reaches storage.
            foreach (var entry in eventData.Context!.ChangeTracker.Entries<Post>().Where(e => e.State == EntityState.Modified))
            {
                entry.Entity.Weight = -1;
            }
            return ValueTask.FromResult(result);
        }
    }

    private static async Task AssertAccess(HttpClient client, int id, bool allowed)
    {
        var url = $"/api/posts/{id}";
        var expected = allowed ? HttpStatusCode.OK : HttpStatusCode.NotFound;
        using var details = await client.GetAsync(url);
        using var photo = await client.GetAsync(url + "/image");
        Assert.Equal(expected, details.StatusCode);
        Assert.Equal(expected, photo.StatusCode);
        Assert.True(details.Headers.CacheControl?.NoStore);
        Assert.True(photo.Headers.CacheControl?.NoStore);
        if (allowed)
        {
            Assert.Equal("image/webp", photo.Content.Headers.ContentType?.MediaType);
        }
    }
}
