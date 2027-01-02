using System.Data;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TightLines.Core.Enums;
using TightLines.Core.Social;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using TightLines.Web.Dtos;

namespace TightLines.Web.Endpoints;

public static class SocialEndpoints
{
    private sealed record SocialRequest(ClaimsPrincipal User, AppDbContext Db, CancellationToken Ct)
    {
        public int ActorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    }

    public static RouteGroupBuilder MapSocialEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api").WithTags("Social").RequireAuthorization();

        group.MapPost("/follows/{userId:int}", FollowUser);
        group.MapDelete("/follows/{userId:int}", Unfollow);
        group.MapPost("/friends/{userId:int}", ([AsParameters] SocialRequest request, int userId) =>
            ChangeFriendship(request, userId, FriendshipAction.Request));
        group.MapPut("/friends/{userId:int}", ([AsParameters] SocialRequest request, int userId) =>
            ChangeFriendship(request, userId, FriendshipAction.Accept));
        group.MapDelete("/friends/{userId:int}", RemoveFriendship);
        group.MapGet("/friends/requests", GetRequests);
        group.MapPost("/blocks/{userId:int}", BlockUser);
        group.MapPost("/blocks", BlockByHandle);
        group.MapDelete("/blocks/{userId:int}", Unblock);
        group.MapGet("/blocks", GetBlocks);

        return group;
    }

    private static Task<IResult> FollowUser([AsParameters] SocialRequest request, int userId) =>
        Write(request, userId, async (db, actor, visibility, ct) =>
        {
            var blocked = await db.BlockedInEitherDirection(actor).ContainsAsync(userId, ct);
            var following = await db.Follows.AnyAsync(f => f.FollowerId == actor && f.FolloweeId == userId, ct);
            switch (FollowRules.Decide(visibility, following, blocked))
            {
                case FollowDecision.Follow:
                    db.Follows.Add(new Follow { FollowerId = actor, FolloweeId = userId });
                    await db.SaveChangesAsync(ct);

                    // A profile update doesn't read follows, so it can commit after our visibility check.
                    // Check the target row just before commit. PostgreSQL forces a retry if it changed
                    // since our snapshot, and holds off subsequent profile edits until we commit.
                    await db.Database.ExecuteSqlAsync($"SELECT id FROM users WHERE id = {userId} FOR SHARE", ct);
                    return TypedResults.NoContent();
                case FollowDecision.AlreadyFollowing:
                    return TypedResults.NoContent();
                case FollowDecision.Blocked:
                    return NotFound();
                default:
                    return Conflict("This profile does not accept new followers.");
            }
        });

    private static Task<IResult> Unfollow([AsParameters] SocialRequest request, int userId) =>
        Write(request, userId, async (db, actor, _, ct) =>
        {
            if (await db.BlockedInEitherDirection(actor).ContainsAsync(userId, ct))
            {
                return NotFound();
            }

            await db.Follows.Where(f => f.FollowerId == actor && f.FolloweeId == userId).ExecuteDeleteAsync(ct);
            return TypedResults.NoContent();
        });

    private static async Task<IResult> RemoveFriendship([AsParameters] SocialRequest request, int userId, string? action)
    {
        FriendshipAction? removal = action switch
        {
            "cancel" => FriendshipAction.Cancel,
            "decline" => FriendshipAction.Decline,
            "unfriend" => FriendshipAction.Unfriend,
            _ => null,
        };

        if (removal is null)
        {
            return Invalid("action", "Choose cancel, decline, or unfriend.");
        }

        return await ChangeFriendship(request, userId, removal.Value);
    }

    private static Task<IResult> ChangeFriendship(SocialRequest request, int userId, FriendshipAction action) =>
        Write(request, userId, async (db, actor, _, ct) =>
        {
            var blocked = await db.BlockedInEitherDirection(actor).ContainsAsync(userId, ct);
            var friendship = await db.FriendshipsBetween(actor, userId).SingleOrDefaultAsync(ct);
            var state = FriendshipRules.GetState(friendship?.Status, friendship?.RequesterId == actor);

            switch (FriendshipRules.Decide(state, action, blocked))
            {
                case FriendshipDecision.SendRequest:
                    db.Friendships.Add(new Friendship { RequesterId = actor, AddresseeId = userId });
                    break;
                case FriendshipDecision.AcceptRequest:
                    friendship!.Status = FriendshipStatus.Accepted;
                    friendship.RespondedAt = DateTimeOffset.UtcNow;
                    break;
                case FriendshipDecision.Remove:
                    db.Friendships.Remove(friendship!);
                    break;
                case FriendshipDecision.NoChange:
                    return TypedResults.NoContent();
                case FriendshipDecision.Blocked:
                    return NotFound();
                default:
                    return Conflict("This action is unavailable for the current friendship.");
            }

            await db.SaveChangesAsync(ct);
            return TypedResults.NoContent();
        });

    private static async Task<IResult> GetRequests([AsParameters] SocialRequest request)
    {
        var actor = request.ActorId;
        var db = request.Db;
        var blocked = db.BlockedInEitherDirection(actor);
        var requests = await (
            from f in db.Friendships
            where f.Status == FriendshipStatus.Pending && (f.RequesterId == actor || f.AddresseeId == actor)
            join user in db.Users on (f.RequesterId == actor ? f.AddresseeId : f.RequesterId) equals user.Id
            where !user.IsBanned && !blocked.Contains(user.Id)
            orderby f.CreatedAt descending, user.Id
            select new
            {
                Incoming = f.AddresseeId == actor,
                User = new SocialUser(user.Id, user.UserName!, user.DisplayName)
            }).ToListAsync(request.Ct);

        return TypedResults.Ok(new FriendRequestsResponse(
            requests.Where(r => r.Incoming).Select(r => r.User).ToArray(),
            requests.Where(r => !r.Incoming).Select(r => r.User).ToArray()));
    }

    private static async Task<IResult> BlockByHandle(
        [AsParameters] SocialRequest request, BlockByHandleRequest body, UserManager<AppUser> users)
    {
        var handle = body.Handle.Trim();
        if (handle.StartsWith('@'))
        {
            handle = handle[1..];
        }

        if (handle.Length is < 3 or > 20 || !Regex.IsMatch(handle, RegisterRequest.HandlePattern))
        {
            return Invalid("handle", "Enter a valid handle of 3 to 20 letters, numbers, hyphens, or underscores.");
        }

        var target = await users.FindByNameAsync(handle);
        if (target is null)
        {
            return NotFound();
        }

        if (target.Id == request.ActorId)
        {
            return Invalid("handle", "You cannot block yourself.");
        }

        return await BlockUser(request, target.Id);
    }

    private static Task<IResult> BlockUser([AsParameters] SocialRequest request, int userId) =>
        Write(request, userId, async (db, actor, _, ct) =>
        {
            if (!await db.Blocks.AnyAsync(b => b.BlockerId == actor && b.BlockedId == userId, ct))
            {
                db.Blocks.Add(new Block { BlockerId = actor, BlockedId = userId });
            }

            await db.Follows.Where(f => (f.FollowerId == actor && f.FolloweeId == userId)
                || (f.FollowerId == userId && f.FolloweeId == actor)).ExecuteDeleteAsync(ct);
            await db.FriendshipsBetween(actor, userId).ExecuteDeleteAsync(ct);
            await db.SaveChangesAsync(ct);

            return TypedResults.NoContent();
        });

    private static Task<IResult> Unblock([AsParameters] SocialRequest request, int userId) =>
        Write(request, userId, async (db, actor, _, ct) =>
        {
            await db.Blocks.Where(b => b.BlockerId == actor && b.BlockedId == userId).ExecuteDeleteAsync(ct);

            return TypedResults.NoContent();
        });

    private static async Task<IResult> GetBlocks([AsParameters] SocialRequest request)
    {
        var actor = request.ActorId;
        var users = await (
            from b in request.Db.Blocks
            where b.BlockerId == actor
            join user in request.Db.Users on b.BlockedId equals user.Id
            where !user.IsBanned
            orderby b.CreatedAt descending, user.Id
            select new SocialUser(user.Id, user.UserName!, user.DisplayName)).ToArrayAsync(request.Ct);

        return TypedResults.Ok(users);
    }

    // A block reads and removes relationships while a new relationship checks for blocks.
    // Retry the whole decision on a fresh snapshot if concurrent writes conflict.
    private static async Task<IResult> Write(SocialRequest request, int userId,
        Func<AppDbContext, int, VisibilityLevel, CancellationToken, Task<IResult>> change)
    {
        var actor = request.ActorId;
        if (actor == userId)
        {
            return Invalid("userId", "Choose another member.");
        }

        var db = request.Db;
        var ct = request.Ct;
        const int maxAttempts = 3;
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            try
            {
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                var visibility = await db.Users.Where(u => u.Id == userId && !u.IsBanned)
                    .Select(u => (VisibilityLevel?)u.ProfileVisibility).SingleOrDefaultAsync(ct);
                if (visibility is null)
                {
                    return NotFound();
                }

                var result = await change(db, actor, visibility.Value, ct);
                if (result is NoContent)
                {
                    await transaction.CommitAsync(ct);
                }

                return result;
            }
            catch (Exception ex) when (ex is DbUpdateConcurrencyException || ex.GetBaseException() is PostgresException
                { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected
                    or PostgresErrorCodes.UniqueViolation })
            {
                db.ChangeTracker.Clear();
            }
        }

        return Conflict("The relationship changed. Refresh and try again.");
    }

    private static IResult NotFound() => TypedResults.Problem(title: "User not found.", statusCode: 404);

    private static IResult Conflict(string message) => TypedResults.Problem(title: message, statusCode: 409);

    private static IResult Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
