using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TightLines.Core.Social;
using TightLines.Core.Visibility;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using TightLines.Web.Dtos;

namespace TightLines.Web.Endpoints;

public static class ProfileEndpoints
{
    internal sealed record ProfileAccess(AppUser Owner, ViewerRelation Viewer, ProfileRelationship? Relationship);

    public static RouteGroupBuilder MapProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/profiles").WithTags("Profiles");

        group.MapGet("/{handle}", GetProfile);
        group.MapPut("/me", UpdateMyProfile).RequireAuthorization();
        group.MapAvatarEndpoints();

        return group;
    }

    private static async Task<Results<Ok<ProfileResponse>, ProblemHttpResult>> GetProfile(
        string handle,
        ClaimsPrincipal principal,
        UserManager<AppUser> userManager,
        AppDbContext db,
        CancellationToken ct)
    {
        var profile = await FindProfile(userManager.NormalizeName(handle), principal.ViewerId(), db, ct);
        return profile is null
            ? ProfileNotFound()
            : TypedResults.Ok(ToResponse(profile.Owner, profile.Viewer, profile.Relationship));
    }

    /// <summary>
    /// Returns null for an unknown handle or a block in either direction. A restricted profile is still returned,
    /// so check <see cref="VisibilityRules.CanView"/> before showing anything that requires full access.
    /// </summary>
    internal static async Task<ProfileAccess?> FindProfile(string normalizedHandle, int? viewerId, AppDbContext db,
        CancellationToken ct)
    {
        var owners = db.Users.AsNoTracking().Where(u => !u.IsBanned && u.NormalizedUserName == normalizedHandle);
        if (viewerId is not int id)
        {
            var owner = await owners.SingleOrDefaultAsync(ct);
            return owner is null ? null : new ProfileAccess(owner, ViewerRelation.Guest, null);
        }

        // Read visibility, blocks and relationships in one database snapshot.
        var blocked = db.BlockedInEitherDirection(id);
        var result = await owners.Where(u => !blocked.Contains(u.Id))
            .Select(u => new
            {
                Owner = u,
                Following = db.Follows.Any(f => f.FollowerId == id && f.FolloweeId == u.Id),
                Friendship = db.Friendships
                    .Where(f => (f.RequesterId == id && f.AddresseeId == u.Id)
                        || (f.RequesterId == u.Id && f.AddresseeId == id))
                    .Select(f => new { f.Status, f.RequesterId })
                    .FirstOrDefault()
            })
            .SingleOrDefaultAsync(ct);

        if (result is null)
        {
            return null;
        }

        if (result.Owner.Id == id)
        {
            return new ProfileAccess(result.Owner, ViewerRelation.Owner, null);
        }

        var state = FriendshipRules.GetState(result.Friendship?.Status, result.Friendship?.RequesterId == id);
        var viewer = new ViewerRelation(false, state == FriendshipState.Friends, result.Following, false);
        var canFollow = FollowRules.Decide(result.Owner.ProfileVisibility, result.Following, isBlocked: false)
            == FollowDecision.Follow;
        var relationship = new ProfileRelationship(result.Following, canFollow, state);
        return new ProfileAccess(result.Owner, viewer, relationship);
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

    private static ProfileResponse ToResponse(AppUser user, ViewerRelation viewer, ProfileRelationship? relationship = null)
    {
        var avatarUrl = AvatarEndpoints.Url(user.UserName!, user.AvatarKey);
        if (!VisibilityRules.CanView(user.ProfileVisibility, viewer))
        {
            return new ProfileResponse(
                user.Id, user.UserName!, user.DisplayName, avatarUrl,
                IsOwner: false, IsRestricted: true,
                Bio: null, CreatedAt: null, ProfileVisibility: null, Relationship: relationship);
        }

        return new ProfileResponse(
            user.Id, user.UserName!, user.DisplayName, avatarUrl,
            IsOwner: viewer.IsOwner, IsRestricted: false,
            user.Bio, user.CreatedAt,
            ProfileVisibility: viewer.IsOwner ? user.ProfileVisibility : null, Relationship: relationship);
    }

    internal static ProblemHttpResult ProfileNotFound() =>
        TypedResults.Problem(title: "Profile not found.", statusCode: StatusCodes.Status404NotFound);
}
