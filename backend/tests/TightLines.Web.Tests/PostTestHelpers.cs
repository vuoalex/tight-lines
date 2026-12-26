using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TightLines.Core.Enums;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Tests;

/// <summary>Helpers shared by the post, feed and interaction tests.</summary>
internal static class PostTestHelpers
{
    /// <summary>Creates a post, or edits it when <paramref name="id"/> is given, through the multipart form.</summary>
    public static async Task<HttpResponseMessage> Save(HttpClient client, int? id = null,
        string visibility = "Public", int? version = null, string? action = null, byte[]? image = null,
        string? alt = null, bool token = true, string text = "  A morning catch  ",
        Action<MultipartFormDataContent>? extra = null)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(text), "text");
        form.Add(new StringContent(visibility), "visibility");
        if (version is int value)
        {
            form.Add(new StringContent(value.ToString()), "version");
        }
        if (action is not null)
        {
            form.Add(new StringContent(action), "imageAction");
        }
        if (image is not null)
        {
            form.Add(new ByteArrayContent(image), "image", "catch.png");
        }
        if (alt is not null)
        {
            form.Add(new StringContent(alt), "imageAltText");
        }
        extra?.Invoke(form);

        using var request = id is null
            ? new HttpRequestMessage(HttpMethod.Post, "/api/posts")
            : new HttpRequestMessage(HttpMethod.Put, $"/api/posts/{id}");
        request.Content = form;
        if (token)
        {
            var csrf = await client.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery");
            request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("requestToken").GetString());
        }
        return await client.SendAsync(request);
    }

    /// <summary>Checks the status and that browsers may not cache the response, then returns its JSON.</summary>
    public static async Task<JsonElement> Read(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    // Relationships

    public static async Task Follow(TestMember follower, TestMember followed) =>
        (await follower.Client.PostAsync(followed.Follow, null)).EnsureSuccessStatusCode();

    public static async Task RequestFriendship(TestMember requester, TestMember recipient) =>
        (await requester.Client.PostAsync(recipient.Friend, null)).EnsureSuccessStatusCode();

    public static async Task BecomeFriends(TestMember requester, TestMember recipient)
    {
        await RequestFriendship(requester, recipient);
        (await recipient.Client.PutAsync(requester.Friend, null)).EnsureSuccessStatusCode();
    }

    public static async Task Block(TestMember blocker, TestMember blocked) =>
        (await blocker.Client.PostAsync(blocked.Block, null)).EnsureSuccessStatusCode();

    // Test data

    public static Post TextPost(TestMember author, VisibilityLevel visibility = VisibilityLevel.Public) => new()
    {
        AuthorId = author.Id,
        Text = "A catch",
        Visibility = visibility,
    };
}
