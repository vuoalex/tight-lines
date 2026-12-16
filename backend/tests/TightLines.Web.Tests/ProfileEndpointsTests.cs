using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace TightLines.Web.Tests;

[Collection(WebCollection.Name)]
public class ProfileEndpointsTests(TightLinesWebFactory factory)
{
    private const string ValidPassword = "fishing-1";

    private async Task<(HttpClient Client, string Handle)> RegisterNewUserAsync()
    {
        var client = factory.CreateClient();
        var id = Guid.NewGuid().ToString("N")[..12];
        var handle = $"p{id}";
        var response = await client.PostAsJsonAsync(
            "/api/auth/register", new { handle, email = $"{handle}@tightlines.test", password = ValidPassword });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (client, handle);
    }

    private static Task<HttpResponseMessage> PutProfileAsync(HttpClient client, object body) =>
        client.PutAsJsonAsync("/api/profiles/me", body);

    private static Task<HttpResponseMessage> PutRawProfileAsync(HttpClient client, string json) =>
        client.PutAsync("/api/profiles/me", new StringContent(json, Encoding.UTF8, "application/json"));

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<JsonElement> GetProfileJsonAsync(HttpClient client, string handle)
    {
        var response = await client.GetAsync($"/api/profiles/{handle}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await JsonAsync(response);
    }

    private static string[] ErrorKeys(JsonElement problem) =>
        problem.GetProperty("errors").EnumerateObject().Select(p => p.Name).ToArray();

    [Fact]
    public async Task GetOwnProfile_ReturnsFullOwnerView()
    {
        var (client, handle) = await RegisterNewUserAsync();

        var profile = await GetProfileJsonAsync(client, handle);

        Assert.Equal(handle, profile.GetProperty("handle").GetString());
        Assert.Equal(handle, profile.GetProperty("displayName").GetString());
        Assert.True(profile.GetProperty("id").GetInt32() > 0);
        Assert.True(profile.GetProperty("isOwner").GetBoolean());
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("relationship").ValueKind);
        Assert.False(profile.GetProperty("isRestricted").GetBoolean());
        Assert.Equal("Public", profile.GetProperty("profileVisibility").GetString());
        Assert.NotEqual(JsonValueKind.Null, profile.GetProperty("createdAt").ValueKind);
    }

    [Fact]
    public async Task GetPublicProfile_AsGuest_ReturnsFullView_WithoutOwnerFields_CaseInsensitive()
    {
        var (owner, handle) = await RegisterNewUserAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutProfileAsync(owner,
            new { displayName = "Pike Hunter", bio = "Lures only.", profileVisibility = "Public" })).StatusCode);

        var profile = await GetProfileJsonAsync(factory.CreateClient(), handle.ToUpperInvariant());

        Assert.Equal(handle, profile.GetProperty("handle").GetString());
        Assert.Equal("Pike Hunter", profile.GetProperty("displayName").GetString());
        Assert.Equal("Lures only.", profile.GetProperty("bio").GetString());
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("relationship").ValueKind);
        Assert.False(profile.GetProperty("isOwner").GetBoolean());
        Assert.False(profile.GetProperty("isRestricted").GetBoolean());
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("profileVisibility").ValueKind);
    }

    [Theory]
    [InlineData("Private")]
    [InlineData("Friends")]
    [InlineData("Followers")]
    public async Task GetNonPublicProfile_AsGuestOrStranger_ReturnsRestrictedView(string visibility)
    {
        var (owner, handle) = await RegisterNewUserAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutProfileAsync(owner,
            new { displayName = "Quiet Angler", bio = "Secret spots.", profileVisibility = visibility })).StatusCode);
        var (stranger, _) = await RegisterNewUserAsync();

        foreach (var viewer in new[] { factory.CreateClient(), stranger })
        {
            var profile = await GetProfileJsonAsync(viewer, handle);

            Assert.True(profile.GetProperty("isRestricted").GetBoolean());
            Assert.False(profile.GetProperty("isOwner").GetBoolean());
            Assert.True(profile.GetProperty("id").GetInt32() > 0);
            Assert.Equal(handle, profile.GetProperty("handle").GetString());
            Assert.Equal("Quiet Angler", profile.GetProperty("displayName").GetString());
            Assert.Equal(JsonValueKind.Null, profile.GetProperty("bio").ValueKind);
            Assert.Equal(JsonValueKind.Null, profile.GetProperty("createdAt").ValueKind);
            Assert.Equal(JsonValueKind.Null, profile.GetProperty("profileVisibility").ValueKind);
        }

        // The owner still sees everything.
        var own = await GetProfileJsonAsync(owner, handle);
        Assert.False(own.GetProperty("isRestricted").GetBoolean());
        Assert.Equal("Secret spots.", own.GetProperty("bio").GetString());
        Assert.Equal(visibility, own.GetProperty("profileVisibility").GetString());
    }

    [Fact]
    public async Task GetUnknownHandle_Returns404ProblemDetails()
    {
        var unknownHandle = $"nobody{Guid.NewGuid():N}"[..20];

        var response = await factory.CreateClient().GetAsync($"/api/profiles/{unknownHandle}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task PutMe_WithoutLogin_Returns401()
    {
        var response = await PutProfileAsync(factory.CreateClient(),
            new { displayName = "Nobody", bio = (string?)null, profileVisibility = "Public" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static readonly string _tooLongDisplayName = new('a', 33);

    /// <summary>
    /// Bad request bodies for PUT /api/profiles/me, each paired with the field the error
    /// should be reported under (null = only check for 400).
    /// The JSON is written out raw so each case shows exactly what the server receives.
    /// </summary>
    public static TheoryData<string, string?> InvalidUpdates => new()
    {
        // Display name is too long.
        {
            $$"""
            {
              "displayName": "{{_tooLongDisplayName}}",
              "profileVisibility": "Public"
            }
            """,
            "displayName"
        },

        // Profile visibility is missing.
        {
            """
            {
              "displayName": "Ok"
            }
            """,
            "profileVisibility"
        },

        // Profile visibility is a number instead of a name. The JSON reader rejects it
        // before validation runs, so there is no field error to check.
        {
            """
            {
              "displayName": "Ok",
              "profileVisibility": 2
            }
            """,
            null
        },
    };

    [Theory]
    [MemberData(nameof(InvalidUpdates))]
    public async Task PutMe_InvalidInput_Returns400(string json, string? expectedErrorKey)
    {
        var (client, _) = await RegisterNewUserAsync();

        var response = await PutRawProfileAsync(client, json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        if (expectedErrorKey is not null)
        {
            Assert.Contains(ErrorKeys(await JsonAsync(response)),
                key => key.Equals(expectedErrorKey, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task PutMe_TrimsDisplayName_AndStoresBlankBioAsNull()
    {
        var (client, handle) = await RegisterNewUserAsync();

        var response = await PutProfileAsync(client,
            new { displayName = "  Trout Whisperer  ", bio = "   ", profileVisibility = "Public" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Read back what was stored, not just what the PUT echoed.
        var stored = await GetProfileJsonAsync(client, handle);
        Assert.Equal("Trout Whisperer", stored.GetProperty("displayName").GetString());
        Assert.Equal(JsonValueKind.Null, stored.GetProperty("bio").ValueKind);
    }
}
