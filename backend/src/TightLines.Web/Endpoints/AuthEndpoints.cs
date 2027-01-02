using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using TightLines.Web.Dtos;

namespace TightLines.Web.Endpoints;

public static class AuthEndpoints
{
    private const string InvalidCredentials = "Invalid email or password.";

    public static RouteGroupBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");

        group.MapPost("/register", Register);
        group.MapPost("/login", Login);
        group.MapPost("/logout", Logout);
        group.MapGet("/me", Me).RequireAuthorization();
        group.MapGet("/antiforgery", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            context.Response.Headers.CacheControl = "no-store";
            return TypedResults.Ok(new { tokens.RequestToken });
        }).RequireAuthorization();

        return group;
    }

    private static async Task<Results<Created<AuthUserResponse>, ValidationProblem>> Register(
        RegisterRequest request,
        UserManager<AppUser> userManager,
        SignInManager<AppUser> signInManager)
    {
        var user = new AppUser
        {
            UserName = request.Handle,
            Email = request.Email,
            DisplayName = request.Handle
        };

        var created = await userManager.CreateAsync(user, request.Password);
        if (!created.Succeeded)
        {
            return TypedResults.ValidationProblem(MapIdentityErrors(created.Errors));
        }

        var addedRole = await userManager.AddToRoleAsync(user, AppRoles.Member);
        if (!addedRole.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not add new user to role '{AppRoles.Member}'. Has the role been seeded?");
        }

        await signInManager.SignInAsync(user, isPersistent: true);

        return TypedResults.Created("/api/auth/me", await ToResponseAsync(user, userManager));
    }

    private static async Task<Results<Ok<AuthUserResponse>, ProblemHttpResult>> Login(
        LoginRequest request,
        UserManager<AppUser> userManager,
        SignInManager<AppUser> signInManager)
    {
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null || user.IsBanned)
        {
            return InvalidCredentialsProblem();
        }

        // Wrong password, locked out and not-allowed all get the same 401 so the response
        // never reveals whether an account exists.
        var result = await signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            return InvalidCredentialsProblem();
        }

        await signInManager.SignInAsync(user, isPersistent: request.RememberMe);

        return TypedResults.Ok(await ToResponseAsync(user, userManager));
    }

    private static async Task<NoContent> Logout(SignInManager<AppUser> signInManager)
    {
        await signInManager.SignOutAsync();

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<AuthUserResponse>, UnauthorizedHttpResult>> Me(
        ClaimsPrincipal principal,
        UserManager<AppUser> userManager,
        SignInManager<AppUser> signInManager)
    {
        var user = await userManager.GetUserAsync(principal);
        if (user is null || user.IsBanned)
        {
            // The account may have been banned or deleted since sign-in.
            await signInManager.SignOutAsync();
            return TypedResults.Unauthorized();
        }

        return TypedResults.Ok(await ToResponseAsync(user, userManager));
    }

    private static ProblemHttpResult InvalidCredentialsProblem() =>
        TypedResults.Problem(title: InvalidCredentials, statusCode: StatusCodes.Status401Unauthorized);

    private static async Task<AuthUserResponse> ToResponseAsync(AppUser user, UserManager<AppUser> userManager)
    {
        var roles = await userManager.GetRolesAsync(user);
        return new AuthUserResponse(user.Id, user.UserName!, user.DisplayName, user.Email!, [.. roles]);
    }

    /// <summary>
    /// Maps Identity error codes to the camelCase field keys the frontend renders errors under.
    /// Codes without a matching field go under "" (shown as a form-level error).
    /// </summary>
    internal static Dictionary<string, string[]> MapIdentityErrors(IEnumerable<IdentityError> errors) =>
        errors
            .GroupBy(e => FieldFor(e.Code), e => e.Description)
            .ToDictionary(g => g.Key, g => g.ToArray());

    private static string FieldFor(string code) => code switch
    {
        _ when code.StartsWith("Password", StringComparison.Ordinal) => "password",
        _ when code.EndsWith("UserName", StringComparison.Ordinal) => "handle",
        _ when code.EndsWith("Email", StringComparison.Ordinal) => "email",
        _ => "",
    };
}
