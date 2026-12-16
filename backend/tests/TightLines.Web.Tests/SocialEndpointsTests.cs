using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using TightLines.Core.Enums;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Tests;

[Collection(WebCollection.Name)]
public class SocialEndpointsTests(TightLinesWebFactory factory)
{
    private sealed record Member(HttpClient Client, int Id, string Handle)
    {
        public string Profile => $"/api/profiles/{Handle}";
        public string Follow => $"/api/follows/{Id}";
        public string Friend => $"/api/friends/{Id}";
        public string Block => $"/api/blocks/{Id}";

        public async Task SetVisibility(string level)
        {
            var response = await Client.PutAsJsonAsync("/api/profiles/me",
                new { displayName = Handle, bio = "Catch log", profileVisibility = level });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var profile = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(JsonValueKind.Null, profile.GetProperty("relationship").ValueKind);
        }
    }

    private async Task<Member> Register(WebApplicationFactory<Program>? host = null)
    {
        var client = (host ?? factory).CreateClient();
        var handle = $"s{Guid.NewGuid():N}"[..13];
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new { handle, email = $"{handle}@tightlines.test", password = "fishing-1" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<JsonElement>();
        return new Member(client, user.GetProperty("id").GetInt32(), handle);
    }

    private static async Task AssertProfile(Member viewer, Member owner, bool restricted = false,
        bool following = false, bool canFollow = true, string state = "None")
    {
        var profile = await viewer.Client.GetFromJsonAsync<JsonElement>(owner.Profile);
        Assert.Equal(restricted, profile.GetProperty("isRestricted").GetBoolean());
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("profileVisibility").ValueKind);
        if (restricted)
        {
            Assert.Equal(JsonValueKind.Null, profile.GetProperty("bio").ValueKind);
            Assert.Equal(JsonValueKind.Null, profile.GetProperty("createdAt").ValueKind);
        }

        var relation = profile.GetProperty("relationship");
        Assert.Equal(following, relation.GetProperty("isFollowing").GetBoolean());
        Assert.Equal(canFollow, relation.GetProperty("canFollow").GetBoolean());
        Assert.Equal(state, relation.GetProperty("friendshipState").GetString());
    }

    private static void AssertUsers(JsonElement list, params Member[] expected)
    {
        Assert.Equal(expected.Length, list.GetArrayLength());
        for (var i = 0; i < expected.Length; i++)
        {
            var user = list[i];
            Assert.Equal(["displayName", "handle", "id"], user.EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal(expected[i].Id, user.GetProperty("id").GetInt32());
            Assert.Equal(expected[i].Handle, user.GetProperty("handle").GetString());
            Assert.Equal(expected[i].Handle, user.GetProperty("displayName").GetString());
        }
    }

    private static async Task AssertRequests(Member member, Member[] incoming, Member[] outgoing)
    {
        var requests = await member.Client.GetFromJsonAsync<JsonElement>("/api/friends/requests");
        AssertUsers(requests.GetProperty("incoming"), incoming);
        AssertUsers(requests.GetProperty("outgoing"), outgoing);
    }

    private static async Task Expect(Task<HttpResponseMessage> request, HttpStatusCode expected = HttpStatusCode.NoContent)
    {
        using var response = await request;
        Assert.Equal(expected, response.StatusCode);
        if (expected is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.NotFound)
        {
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
    }

    [Theory]
    [InlineData("POST", "follows/1")]
    [InlineData("DELETE", "follows/1")]
    [InlineData("POST", "friends/1")]
    [InlineData("PUT", "friends/1")]
    [InlineData("DELETE", "friends/1?action=cancel")]
    [InlineData("GET", "friends/requests")]
    [InlineData("POST", "blocks/1")]
    [InlineData("POST", "blocks")]
    [InlineData("DELETE", "blocks/1")]
    [InlineData("GET", "blocks")]
    public async Task SocialRoutes_RequireAuthentication(string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), $"/api/{path}");
        if (method == "POST" && path == "blocks")
        {
            request.Content = JsonContent.Create(new { handle = "alice" });
        }

        await Expect(factory.CreateClient().SendAsync(request), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Follows_AreDirectional_AndPrivateRetainsOnlyExistingFollowers()
    {
        var alice = await Register();
        var bob = await Register();
        await alice.SetVisibility("Followers");
        await bob.SetVisibility("Followers");

        await AssertProfile(alice, bob, restricted: true);
        await Expect(alice.Client.PostAsync(bob.Follow, null));
        await Expect(alice.Client.PostAsync(bob.Follow, null));
        await AssertProfile(alice, bob, following: true, canFollow: false);
        await AssertProfile(bob, alice, restricted: true);
        await Expect(bob.Client.PostAsync(alice.Follow, null));

        await bob.SetVisibility("Private");
        await Expect(alice.Client.PostAsync(bob.Follow, null));
        await AssertProfile(alice, bob, restricted: true, following: true, canFollow: false);
        await Expect(alice.Client.DeleteAsync(bob.Follow));
        await Expect(alice.Client.DeleteAsync(bob.Follow));
        await Expect(alice.Client.PostAsync(bob.Follow, null), HttpStatusCode.Conflict);
        await AssertProfile(alice, bob, restricted: true, canFollow: false);
        await AssertProfile(bob, alice, following: true, canFollow: false);
        await bob.SetVisibility("Friends");
        await Expect(alice.Client.PostAsync(bob.Follow, null));
        await AssertProfile(alice, bob, restricted: true, following: true, canFollow: false);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Friendship_AcceptOrCrossedRequest_ChangesAccessAndProtectsAgainstStaleCancel(bool crossed)
    {
        var alice = await Register();
        var bob = await Register();
        await alice.SetVisibility("Friends");
        await bob.SetVisibility("Followers");
        await Expect(alice.Client.PostAsync(bob.Friend, null));
        await Expect(alice.Client.PostAsync(bob.Friend, null));
        await AssertProfile(alice, bob, restricted: true, state: "OutgoingPending");
        await AssertProfile(bob, alice, restricted: true, state: "IncomingPending");
        await AssertRequests(alice, [], [bob]);
        await AssertRequests(bob, [alice], []);
        await Expect(alice.Client.PutAsync(bob.Friend, null), HttpStatusCode.Conflict);

        await Expect(crossed ? bob.Client.PostAsync(alice.Friend, null) : bob.Client.PutAsync(alice.Friend, null));
        await Expect(bob.Client.PutAsync(alice.Friend, null));
        await Expect(alice.Client.DeleteAsync(bob.Friend + "?action=cancel"), HttpStatusCode.Conflict);
        await AssertRequests(alice, [], []);
        await AssertRequests(bob, [], []);
        await AssertProfile(bob, alice, state: "Friends");
        await AssertProfile(alice, bob, state: "Friends");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var friendship = await db.Friendships.SingleAsync(f => f.RequesterId == alice.Id && f.AddresseeId == bob.Id);
        Assert.Equal(FriendshipStatus.Accepted, friendship.Status);
        Assert.NotNull(friendship.RespondedAt);

        await Expect(alice.Client.PostAsync(bob.Follow, null));
        await bob.SetVisibility("Private");
        await AssertProfile(alice, bob, restricted: true, following: true, canFollow: false, state: "Friends");
        await Expect(bob.Client.DeleteAsync(alice.Friend + "?action=unfriend"));
        await AssertProfile(alice, bob, restricted: true, following: true, canFollow: false);
        await AssertProfile(bob, alice, restricted: true);
    }

    [Fact]
    public async Task PendingRequests_RespectDirectionAndSupportPrivateProfiles()
    {
        var alice = await Register();
        var bob = await Register();
        var charlie = await Register();
        await alice.SetVisibility("Private");
        await Expect(bob.Client.PostAsync(alice.Friend, null));
        await Expect(charlie.Client.PostAsync(alice.Friend, null));
        await AssertRequests(alice, [charlie, bob], []);
        await Expect(alice.Client.DeleteAsync(bob.Friend + "?action=cancel"), HttpStatusCode.Conflict);
        await Expect(bob.Client.DeleteAsync(alice.Friend + "?action=decline"), HttpStatusCode.Conflict);
        await Expect(alice.Client.DeleteAsync(bob.Friend + "?action=decline"));
        await Expect(charlie.Client.DeleteAsync(alice.Friend + "?action=cancel"));
        await AssertRequests(alice, [], []);
        await AssertRequests(bob, [], []);
        await AssertRequests(charlie, [], []);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Block_CleansUpBothDirections_AndUnblockRemovesOnlyOwnBlock(bool accepted)
    {
        var alice = await Register();
        var bob = await Register();
        var charlie = await Register();
        await Expect(alice.Client.PostAsync(bob.Follow, null));
        await Expect(bob.Client.PostAsync(alice.Follow, null));
        await Expect(charlie.Client.PostAsync(alice.Follow, null));
        await Expect(alice.Client.PostAsync(bob.Friend, null));
        if (accepted)
        {
            await Expect(bob.Client.PutAsync(alice.Friend, null));
        }

        await Expect(alice.Client.PostAsync(bob.Block, null));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Follows.AnyAsync(f =>
            (f.FollowerId == alice.Id && f.FolloweeId == bob.Id) ||
            (f.FollowerId == bob.Id && f.FolloweeId == alice.Id)));
        Assert.False(await db.Friendships.AnyAsync(f => f.RequesterId == alice.Id && f.AddresseeId == bob.Id));

        await Expect(alice.Client.PostAsync(bob.Block, null));
        await Expect(alice.Client.GetAsync(bob.Profile), HttpStatusCode.NotFound);
        await Expect(bob.Client.GetAsync(alice.Profile), HttpStatusCode.NotFound);
        await Expect(bob.Client.PostAsync(alice.Follow, null), HttpStatusCode.NotFound);
        await Expect(alice.Client.PostAsync(bob.Friend, null), HttpStatusCode.NotFound);
        await Expect(bob.Client.PutAsync(alice.Friend, null), HttpStatusCode.NotFound);
        await AssertRequests(alice, [], []);
        await AssertRequests(bob, [], []);
        await AssertProfile(charlie, alice, following: true, canFollow: false);
        AssertUsers(await alice.Client.GetFromJsonAsync<JsonElement>("/api/blocks"), bob);
        AssertUsers(await bob.Client.GetFromJsonAsync<JsonElement>("/api/blocks"));

        await Expect(bob.Client.PostAsJsonAsync("/api/blocks", new { handle = $"  @{alice.Handle.ToUpperInvariant()} " }));
        await Expect(alice.Client.DeleteAsync(bob.Block));
        await Expect(alice.Client.DeleteAsync(bob.Block));
        AssertUsers(await alice.Client.GetFromJsonAsync<JsonElement>("/api/blocks"));
        AssertUsers(await bob.Client.GetFromJsonAsync<JsonElement>("/api/blocks"), alice);
        await Expect(alice.Client.GetAsync(bob.Profile), HttpStatusCode.NotFound);
        await Expect(bob.Client.GetAsync(alice.Profile), HttpStatusCode.NotFound);
        await Expect(bob.Client.DeleteAsync(alice.Block));
        await AssertProfile(alice, bob);
        await AssertProfile(bob, alice);
    }

    [Fact]
    public async Task SettingsLists_BreakTimestampTiesByUserId()
    {
        var alice = await Register();
        var bob = await Register();
        var charlie = await Register();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var createdAt = DateTimeOffset.UtcNow;
        db.Friendships.AddRange(
            new Friendship { RequesterId = alice.Id, AddresseeId = charlie.Id, CreatedAt = createdAt },
            new Friendship { RequesterId = alice.Id, AddresseeId = bob.Id, CreatedAt = createdAt });
        await db.SaveChangesAsync();
        await AssertRequests(alice, [], [bob, charlie]);

        await Expect(alice.Client.PostAsync(charlie.Block, null));
        await Expect(alice.Client.PostAsync(bob.Block, null));
        await db.Blocks.Where(b => b.BlockerId == alice.Id).ExecuteUpdateAsync(b => b.SetProperty(x => x.CreatedAt, createdAt));
        AssertUsers(await alice.Client.GetFromJsonAsync<JsonElement>("/api/blocks"), bob, charlie);
    }

    [Fact]
    public async Task InvalidInput_SelfActionsAndMissingTargets_AreRejected()
    {
        var user = await Register();
        var client = user.Client;
        await Expect(client.PostAsync(user.Follow, null), HttpStatusCode.BadRequest);
        await Expect(client.PostAsync(user.Friend, null), HttpStatusCode.BadRequest);
        await Expect(client.PostAsync(user.Block, null), HttpStatusCode.BadRequest);
        foreach (var handle in new[] { user.Handle, "@@alice", "a", "a b", " ", new string('x', 21) })
        {
            await Expect(client.PostAsJsonAsync("/api/blocks", new { handle }), HttpStatusCode.BadRequest);
        }

        await Expect(client.PostAsJsonAsync("/api/blocks", new { handle = $"z{user.Handle}" }), HttpStatusCode.NotFound);
        await Expect(client.PostAsync("/api/follows/2147483647", null), HttpStatusCode.NotFound);
        await Expect(client.PostAsync("/api/friends/2147483647", null), HttpStatusCode.NotFound);
        await Expect(client.PostAsync("/api/blocks/2147483647", null), HttpStatusCode.NotFound);
        await Expect(client.PostAsJsonAsync("/api/blocks", new { }), HttpStatusCode.BadRequest);
        var other = await Register();
        await Expect(client.DeleteAsync(other.Friend), HttpStatusCode.BadRequest);
        await Expect(client.DeleteAsync(other.Friend + "?action=accept"), HttpStatusCode.BadRequest);
    }

    private WebApplicationFactory<Program> WithPausedInsert(PauseRelationshipInsert pause) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(pause))));

    [Fact]
    public async Task ProfileGoesPrivateBeforeFollowInsert_NewFollowIsRejected()
    {
        var pause = new PauseRelationshipInsert();
        await using var host = WithPausedInsert(pause);
        var alice = await Register(host);
        var bob = await Register(host);

        var follow = alice.Client.PostAsync(bob.Follow, null);
        try
        {
            await pause.Ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await bob.SetVisibility("Private");
        }
        finally
        {
            pause.Resume.SetResult();
        }

        await Expect(follow, HttpStatusCode.Conflict);
        await AssertProfile(alice, bob, restricted: true, canFollow: false);
    }

    [Theory]
    [InlineData("follows")]
    [InlineData("friends")]
    public async Task BlockDuringRelationshipWrite_LeavesOnlyBlock(string route)
    {
        var pause = new PauseRelationshipInsert();
        await using var host = WithPausedInsert(pause);
        var alice = await Register(host);
        var bob = await Register(host);

        // Alice has checked for blocks. Let Bob's independent request commit before her insert.
        var write = alice.Client.PostAsync($"/api/{route}/{bob.Id}", null);
        try
        {
            await pause.Ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await Expect(bob.Client.PostAsync(alice.Block, null));
        }
        finally
        {
            pause.Resume.SetResult();
        }

        await Expect(write, HttpStatusCode.NotFound);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Blocks.AnyAsync(b => b.BlockerId == bob.Id && b.BlockedId == alice.Id));
        Assert.False(await db.Follows.AnyAsync(f => f.FollowerId == alice.Id && f.FolloweeId == bob.Id));
        Assert.False(await db.Friendships.AnyAsync(f => f.RequesterId == alice.Id && f.AddresseeId == bob.Id));
    }

    private sealed class PauseRelationshipInsert : SaveChangesInterceptor
    {
        public TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries().Any(e =>
                e.State == EntityState.Added && e.Entity is Follow or Friendship))
            {
                Ready.TrySetResult();
                await Resume.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            }

            return result;
        }
    }
}
