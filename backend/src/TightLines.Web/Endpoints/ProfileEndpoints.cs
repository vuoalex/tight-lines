using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using TightLines.Core.Visibility;
using TightLines.Web.Data.Entities;
using TightLines.Web.Dtos;

namespace TightLines.Web.Endpoints;

public static class ProfileEndpoints
{
    public static RouteGroupBuilder MapProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/profiles").WithTags("Profiles");

        group.MapGet("/{handle}", GetProfile);
        group.MapPut("/me", UpdateMyProfile).RequireAuthorization();

        return group;
    }

    private static async Task<Results<Ok<ProfileResponse>, ProblemHttpResult>> GetProfile(
        string handle,
        ClaimsPrincipal principal,
        UserManager<AppUser> userManager)
    {
        var owner = await userManager.FindByNameAsync(handle);
        if (owner is null)
        {
            return ProfileNotFound();
        }

        var viewer = await ResolveViewerAsync(GetViewerId(principal, userManager), owner.Id);

        if (viewer.IsBlocked)
        {
            return ProfileNotFound();
        }

        return TypedResults.Ok(ToResponse(owner, viewer));
    }

    private static async Task<Results<Ok<ProfileResponse>, ValidationProblem, UnauthorizedHttpResult>> UpdateMyProfile(
        UpdateProfileRequest request,
        ClaimsPrincipal principal,
        UserManager<AppUser> userManager)
    {
        var user = await userManager.GetUserAsync(principal);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        var displayName = request.DisplayName.Trim();
        if (displayName.Length == 0)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["displayName"] = ["Display name is required."],
            });
        }

        user.DisplayName = displayName;
        user.Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();
        user.ProfileVisibility = request.ProfileVisibility!.Value;

        var updated = await userManager.UpdateAsync(user);
        if (!updated.Succeeded)
        {
            return TypedResults.ValidationProblem(AuthEndpoints.MapIdentityErrors(updated.Errors));
        }

        return TypedResults.Ok(ToResponse(user, ViewerRelation.Owner));
    }

    private static Task<ViewerRelation> ResolveViewerAsync(int? viewerId, int ownerId) =>
        Task.FromResult(viewerId == ownerId ? ViewerRelation.Owner : ViewerRelation.Guest);

    private static int? GetViewerId(ClaimsPrincipal principal, UserManager<AppUser> userManager) =>
        int.TryParse(userManager.GetUserId(principal), out var id) ? id : null;

    private static ProfileResponse ToResponse(AppUser user, ViewerRelation viewer)
    {
        if (!VisibilityRules.CanView(user.ProfileVisibility, viewer))
        {
            return new ProfileResponse(
                user.Id, user.UserName!, user.DisplayName,
                IsOwner: false, IsRestricted: true,
                Bio: null, CreatedAt: null, ProfileVisibility: null);
        }

        return new ProfileResponse(
            user.Id, user.UserName!, user.DisplayName,
            IsOwner: viewer.IsOwner, IsRestricted: false,
            user.Bio, user.CreatedAt,
            ProfileVisibility: viewer.IsOwner ? user.ProfileVisibility : null);
    }

    private static ProblemHttpResult ProfileNotFound() =>
        TypedResults.Problem(title: "Profile not found.", statusCode: StatusCodes.Status404NotFound);
}
