using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using TightLines.Web.Data;
using TightLines.Web.Services;

namespace TightLines.Web.Tests;

[Collection(WebCollection.Name)]
public class AvatarEndpointsTests(TightLinesWebFactory factory)
{
    private const string EditUrl = "/api/profiles/me/avatar";
    private const string TokenUrl = "/api/auth/antiforgery";

    private sealed record Member(HttpClient Client, int Id, string Handle)
    {
        public string Profile => $"/api/profiles/{Handle}";
        public string Avatar => $"{Profile}/avatar";
    }

    private async Task<Member> Register(WebApplicationFactory<Program>? host = null)
    {
        var client = (host ?? factory).CreateClient();
        var handle = $"a{Guid.NewGuid():N}"[..13];
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new { handle, email = $"{handle}@tightlines.test", password = "fishing-1" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<JsonElement>();
        return new Member(client, user.GetProperty("id").GetInt32(), handle);
    }

    private static async Task<string> Token(HttpClient client)
    {
        var response = await client.GetAsync(TokenUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        return json.GetProperty("requestToken").GetString()!;
    }

    private static async Task<HttpResponseMessage> Upload(HttpClient client, string? token, params byte[][] files)
    {
        using var form = new MultipartFormDataContent();
        if (files.Length == 0)
        {
            form.Add(new StringContent("no file"), "image");
        }
        foreach (var bytes in files)
        {
            form.Add(new ByteArrayContent(bytes), "image", "ignored.txt");
        }

        using var request = new HttpRequestMessage(HttpMethod.Put, EditUrl) { Content = form };
        if (token is not null)
        {
            request.Headers.Add("X-CSRF-TOKEN", token);
        }

        return await client.SendAsync(request);
    }

    private async Task<string?> StoredKey(Member member)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.Where(u => u.Id == member.Id).Select(u => u.AvatarKey).SingleAsync();
    }

    private string[] StoredFiles() => Directory.Exists(factory.UploadsPath)
        ? Directory.GetFiles(factory.UploadsPath).Order().ToArray()
        : [];

    [Fact]
    public async Task GuestCannotGetTokenUploadOrDelete()
    {
        var guest = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(TokenUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Upload(guest, null, TestImages.Png())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.DeleteAsync(EditUrl)).StatusCode);
    }

    [Fact]
    public async Task MissingInvalidAndOtherUsersTokens_DoNotWriteFiles()
    {
        var owner = await Register();
        var other = await Register();
        var before = StoredFiles();
        var valid = await Token(owner.Client);
        foreach (var token in new[] { null, "invalid", await Token(other.Client) })
        {
            var response = await Upload(owner.Client, token, TestImages.Png());
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.Null(await StoredKey(owner));
        Assert.Equal(before, StoredFiles());
        Assert.Equal(HttpStatusCode.NoContent, (await Upload(owner.Client, valid, TestImages.Png())).StatusCode);
    }

    [Fact]
    public async Task UploadRequiresMultipart()
    {
        var owner = await Register();
        owner.Client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", await Token(owner.Client));
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["image"] = "text" });
        var response = await owner.Client.PutAsync(EditUrl, form);
        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.UnsupportedMediaType });
    }

    [Fact]
    public async Task GuestCanSeeAvatarAtEveryProfileLevel_WithoutExposingTheKey()
    {
        var owner = await Register();
        var guest = factory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(owner.Avatar)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync("/api/profiles/unknown-123/avatar")).StatusCode);
        var upload = await Upload(owner.Client, await Token(owner.Client), TestImages.Png());
        Assert.Equal(HttpStatusCode.NoContent, upload.StatusCode);
        var key = Assert.IsType<string>(await StoredKey(owner));
        Assert.EndsWith(".webp", key);

        foreach (var level in new[] { "Private", "Friends", "Followers", "Public" })
        {
            var edit = await owner.Client.PutAsJsonAsync("/api/profiles/me",
                new { displayName = owner.Handle, profileVisibility = level });
            Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
            var profile = await guest.GetFromJsonAsync<JsonElement>(owner.Profile);
            Assert.Equal(level != "Public", profile.GetProperty("isRestricted").GetBoolean());
            Assert.Equal(owner.Avatar, profile.GetProperty("avatarUrl").GetString());
            Assert.DoesNotContain(key, profile.GetRawText());

            var read = await guest.GetAsync($"/api/profiles/{owner.Handle.ToUpperInvariant()}/avatar");
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            Assert.True(read.Headers.CacheControl?.NoStore);
            Assert.Equal("image/webp", read.Content.Headers.ContentType?.MediaType);
            Assert.Equal(File.ReadAllBytes(Path.Combine(factory.UploadsPath, key)), await read.Content.ReadAsByteArrayAsync());
        }

        File.Delete(Path.Combine(factory.UploadsPath, key));
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(owner.Avatar)).StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BlockInEitherDirection_DeniesAnAlreadyKnownAvatarUrl(bool ownerBlocks)
    {
        var owner = await Register();
        var viewer = await Register();
        var upload = await Upload(owner.Client, await Token(owner.Client), TestImages.Png());
        Assert.Equal(HttpStatusCode.NoContent, upload.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.Client.GetAsync(owner.Avatar)).StatusCode);

        var (actor, target) = ownerBlocks ? (owner, viewer) : (viewer, owner);
        var block = await actor.Client.PostAsync($"/api/blocks/{target.Id}", null);
        Assert.Equal(HttpStatusCode.NoContent, block.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.Client.GetAsync(owner.Avatar)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync(owner.Avatar)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync(owner.Avatar)).StatusCode);
    }

    [Fact]
    public async Task InvalidUploads_LeaveThePreviousImageAndDatabaseIntact()
    {
        var owner = await Register();
        var client = owner.Client;
        var token = await Token(client);
        var png = TestImages.Png();
        Assert.Equal(HttpStatusCode.NoContent, (await Upload(client, token, png)).StatusCode);
        var key = await StoredKey(owner);
        var before = StoredFiles();

        foreach (var files in new byte[][][] { [], [[]], [[1, 2, 3]], [png, png] })
        {
            var response = await Upload(client, token, files);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(problem.TryGetProperty("errors", out var errors) && errors.TryGetProperty("image", out _),
                $"Unexpected response for {files.Length} files: {problem}");
        }

        var tooLarge = await Upload(client, token, new byte[ImageProcessor.MaxFileBytes + 1]);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);
        var half = new byte[ImageProcessor.MaxRequestBytes / 2];
        var tooMuchOverhead = await Upload(client, token, half, half);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooMuchOverhead.StatusCode);

        Assert.Equal(key, await StoredKey(owner));
        Assert.Equal(before, StoredFiles());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(owner.Avatar)).StatusCode);
    }

    [Fact]
    public async Task ReplaceAndDelete_RemoveOldFilesAndClearProfileUrl()
    {
        var owner = await Register();
        var client = owner.Client;
        var before = StoredFiles();
        Assert.Equal(HttpStatusCode.NoContent, (await Upload(client, await Token(client), TestImages.Png())).StatusCode);
        var original = Assert.IsType<string>(await StoredKey(owner));
        Assert.Equal(HttpStatusCode.NoContent, (await Upload(client, await Token(client), TestImages.Png())).StatusCode);
        var replacement = Assert.IsType<string>(await StoredKey(owner));
        Assert.NotEqual(original, replacement);
        Assert.False(File.Exists(Path.Combine(factory.UploadsPath, original)));
        Assert.True(File.Exists(Path.Combine(factory.UploadsPath, replacement)));

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(EditUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(EditUrl)).StatusCode);
        Assert.Null(await StoredKey(owner));
        Assert.Equal(before, StoredFiles());
        var profile = await client.GetFromJsonAsync<JsonElement>(owner.Profile);
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("avatarUrl").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(owner.Avatar)).StatusCode);
    }

    [Theory]
    [InlineData(true, HttpStatusCode.Conflict)]
    [InlineData(false, HttpStatusCode.InternalServerError)]
    public async Task FailedSave_OnlyDeletesTheNewFileOnConfirmedConflict(bool conflict, HttpStatusCode expected)
    {
        var interceptor = new FailAvatarSave();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(interceptor))));
        var owner = await Register(host);
        var token = await Token(owner.Client);
        Assert.Equal(HttpStatusCode.NoContent, (await Upload(owner.Client, token, TestImages.Png())).StatusCode);
        var key = Assert.IsType<string>(await StoredKey(owner));
        var before = StoredFiles();
        Assert.Contains(Path.Combine(factory.UploadsPath, key), before);

        interceptor.Failure = conflict ? new DbUpdateConcurrencyException() : new DbUpdateException();
        var response = await Upload(owner.Client, token, TestImages.Png());
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(key, await StoredKey(owner));
        if (conflict)
        {
            Assert.Equal(before, StoredFiles());
        }
        else
        {
            Assert.Single(StoredFiles().Except(before));
        }
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync(owner.Avatar)).StatusCode);
    }

    private sealed class FailAvatarSave : SaveChangesInterceptor
    {
        public Exception? Failure { get; set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            return ValueTask.FromResult(result);
        }
    }
}
