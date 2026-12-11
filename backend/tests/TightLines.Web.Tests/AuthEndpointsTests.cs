using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace TightLines.Web.Tests;

[Collection(WebCollection.Name)]
public class AuthEndpointsTests(TightLinesWebFactory factory)
{
    private const string ValidPassword = "fishing-1";

    // The test database is shared between runs, so every account gets a unique handle/email.
    private static (string Handle, string Email) NewIdentity()
    {
        var id = Guid.NewGuid().ToString("N")[..12];
        return ($"t{id}", $"t{id}@tightlines.test");
    }

    private static Task<HttpResponseMessage> RegisterAsync(HttpClient client, string handle, string email, string password = ValidPassword) =>
        client.PostAsJsonAsync("/api/auth/register", new { handle, email, password });

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/auth/login", new { email, password });

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static string[] ErrorKeys(JsonElement problem) =>
        problem.GetProperty("errors").EnumerateObject().Select(p => p.Name).ToArray();

    [Fact]
    public async Task Register_CreatesMemberAndSetsSecureCookie_MeReturnsUser()
    {
        var client = factory.CreateClient();
        var (handle, email) = NewIdentity();

        var register = await RegisterAsync(client, handle, email);

        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        Assert.Equal("/api/auth/me", register.Headers.Location?.OriginalString);
        var setCookie = Assert.Single(register.Headers.GetValues("Set-Cookie"));
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=", setCookie, StringComparison.OrdinalIgnoreCase);

        var me = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var body = await JsonAsync(me);
        Assert.Equal(handle, body.GetProperty("handle").GetString());
        Assert.Equal(handle, body.GetProperty("displayName").GetString());
        Assert.Equal(email, body.GetProperty("email").GetString());
        Assert.Equal(["Member"], body.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
    }

    [Fact]
    public async Task Register_DuplicateOrInvalid_ReturnsFieldErrors()
    {
        var client = factory.CreateClient();
        var (handle, email) = NewIdentity();
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync(client, handle, email)).StatusCode);
        var (otherHandle, otherEmail) = NewIdentity();

        // Same handle in different case: uniqueness is case-insensitive.
        var duplicateHandle = await RegisterAsync(factory.CreateClient(), handle.ToUpperInvariant(), otherEmail);
        var duplicateEmail = await RegisterAsync(factory.CreateClient(), otherHandle, email);
        var weakPassword = await RegisterAsync(factory.CreateClient(), otherHandle, otherEmail, "nodigitshere");
        var invalidDto = await RegisterAsync(factory.CreateClient(), "bad@handle", otherEmail);

        Assert.Equal(HttpStatusCode.BadRequest, duplicateHandle.StatusCode);
        Assert.Contains("handle", ErrorKeys(await JsonAsync(duplicateHandle)));

        Assert.Equal(HttpStatusCode.BadRequest, duplicateEmail.StatusCode);
        Assert.Contains("email", ErrorKeys(await JsonAsync(duplicateEmail)));

        Assert.Equal(HttpStatusCode.BadRequest, weakPassword.StatusCode);
        Assert.Contains("password", ErrorKeys(await JsonAsync(weakPassword)));

        Assert.Equal(HttpStatusCode.BadRequest, invalidDto.StatusCode);
        Assert.Equal("application/problem+json", invalidDto.Content.Headers.ContentType?.MediaType);
        Assert.Contains(ErrorKeys(await JsonAsync(invalidDto)), k => k.Equals("handle", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Login_WrongPasswordAndUnknownEmail_ReturnSameGeneric401()
    {
        var (handle, email) = NewIdentity();
        await RegisterAsync(factory.CreateClient(), handle, email);

        var wrongPassword = await LoginAsync(factory.CreateClient(), email, "wrong-pass-1");
        var unknownEmail = await LoginAsync(factory.CreateClient(), $"nobody-{Guid.NewGuid():N}@tightlines.test", ValidPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        var wrongTitle = (await JsonAsync(wrongPassword)).GetProperty("title").GetString();
        var unknownTitle = (await JsonAsync(unknownEmail)).GetProperty("title").GetString();
        Assert.Equal("Invalid email or password.", wrongTitle);
        Assert.Equal(wrongTitle, unknownTitle);
    }

    [Fact]
    public async Task Login_AfterFiveFailures_IsLockedOut_ButStillGeneric401()
    {
        var (handle, email) = NewIdentity();
        await RegisterAsync(factory.CreateClient(), handle, email);
        var client = factory.CreateClient();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, email, "wrong-pass-1")).StatusCode);
        }

        var correctPassword = await LoginAsync(client, email, ValidPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, correctPassword.StatusCode);
        Assert.Equal("Invalid email or password.", (await JsonAsync(correctPassword)).GetProperty("title").GetString());
    }

    [Fact]
    public async Task AdminPing_EnforcesAdminRole()
    {
        var guest = factory.CreateClient();
        var member = factory.CreateClient();
        var (handle, email) = NewIdentity();
        await RegisterAsync(member, handle, email);
        var admin = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK,
            (await LoginAsync(admin, TightLinesWebFactory.AdminEmail, TightLinesWebFactory.AdminPassword)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/admin/ping")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/admin/ping")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.GetAsync("/api/admin/ping")).StatusCode);
    }

    [Fact]
    public async Task Logout_ClearsSession_AndIsIdempotentForGuests()
    {
        var client = factory.CreateClient();
        var (handle, email) = NewIdentity();
        await RegisterAsync(client, handle, email);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);

        var logout = await client.PostAsync("/api/auth/logout", null);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await factory.CreateClient().PostAsync("/api/auth/logout", null)).StatusCode);
    }
}
