using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TightLines.Web.Tests;

/// <summary>A registered member with a separate cookie session for each test client.</summary>
internal sealed record TestMember(HttpClient Client, int Id, string Handle)
{
    public string Profile => $"/api/profiles/{Handle}";
    public string Avatar => $"{Profile}/avatar";
    public string ProfilePosts => $"{Profile}/posts";
    public string Follow => $"/api/follows/{Id}";
    public string Friend => $"/api/friends/{Id}";
    public string Block => $"/api/blocks/{Id}";

    public static async Task<TestMember> Register(WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient();
        var handle = $"m{Guid.NewGuid():N}"[..13];
        using var response = await client.PostAsJsonAsync("/api/auth/register",
            new { handle, email = $"{handle}@tightlines.test", password = "fishing-1" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<JsonElement>();
        return new TestMember(client, user.GetProperty("id").GetInt32(), handle);
    }

    public async Task SetVisibility(string level)
    {
        using var response = await Client.PutAsJsonAsync("/api/profiles/me",
            new { displayName = Handle, bio = "Catch log", profileVisibility = level });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("relationship").ValueKind);
    }
}
