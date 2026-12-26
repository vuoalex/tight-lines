using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Tests;

[Collection(WebCollection.Name)]
public class IdentitySeederTests(TightLinesWebFactory factory)
{
    private const string SeedPassword = "seed-password-1";
    private readonly string _handle = $"s{Guid.NewGuid():N}"[..13];
    private string Email => $"{_handle}@tightlines.test";

    // Override the seed only for this host. The shared test database and factory stay configured as usual.
    private WebApplicationFactory<Program> WithSeed(string? email, string? password) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seed:AdminEmail"] = email,
                ["Seed:AdminPassword"] = password,
                ["Seed:AdminHandle"] = _handle,
            })));

    [Fact]
    public async Task ExistingMember_WithMatchingEmail_IsNeverPromoted()
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var member = new AppUser { UserName = _handle, DisplayName = _handle, Email = Email };
        Assert.True((await users.CreateAsync(member, "member-password-1")).Succeeded);
        Assert.True((await users.AddToRoleAsync(member, AppRoles.Member)).Succeeded);

        await using var host = WithSeed(Email.ToUpperInvariant(), SeedPassword);
        using var check = host.Services.CreateScope();
        var reader = check.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var stored = Assert.IsType<AppUser>(await reader.FindByEmailAsync(Email));
        Assert.Equal(member.Id, stored.Id);
        Assert.Equal([AppRoles.Member], await reader.GetRolesAsync(stored));
        Assert.True(await reader.CheckPasswordAsync(stored, "member-password-1"));
    }

    [Fact]
    public async Task NewAdmin_GetsBothRoles_AndSubsequentStartupPreservesCredentials()
    {
        await using var first = WithSeed(Email, SeedPassword);
        using var scope = first.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var admin = Assert.IsType<AppUser>(await users.FindByEmailAsync(Email));
        Assert.Equal(_handle, admin.UserName);
        Assert.Equal(_handle, admin.DisplayName);
        Assert.True(await users.IsInRoleAsync(admin, AppRoles.Member));
        Assert.True(await users.IsInRoleAsync(admin, AppRoles.Admin));

        await using var second = WithSeed(Email, "different-password-2");
        using var check = second.Services.CreateScope();
        var reader = check.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var stored = Assert.IsType<AppUser>(await reader.FindByEmailAsync(Email));
        Assert.Equal(admin.Id, stored.Id);
        Assert.True(await reader.CheckPasswordAsync(stored, SeedPassword));
        Assert.True(await reader.IsInRoleAsync(stored, AppRoles.Admin));
    }

    [Theory]
    [InlineData(false, SeedPassword)]
    [InlineData(true, null)]
    [InlineData(true, "weak")]
    public async Task MissingOrInvalidCredentials_CreateNoAccount(bool includeEmail, string? password)
    {
        await using var host = WithSeed(includeEmail ? Email : null, password);
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        Assert.Null(await users.FindByNameAsync(_handle));
    }
}
