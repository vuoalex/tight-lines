using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using TightLines.Web.Services;

namespace TightLines.Web.Endpoints;

internal static class AvatarEndpoints
{
    public static void MapAvatarEndpoints(this RouteGroupBuilder profiles)
    {
        profiles.MapGet("/{handle}/avatar", GetAvatar);
        profiles.MapPut("/me/avatar", UploadAvatar).RequireAuthorization();
        profiles.MapDelete("/me/avatar", RemoveAvatar).RequireAuthorization();
    }

    private static async Task<IResult> GetAvatar(string handle, HttpContext context,
        UserManager<AppUser> users, AppDbContext db, IImageStorageService storage, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        var normalized = users.NormalizeName(handle);
        var owners = db.Users.Where(u => u.NormalizedUserName == normalized);
        if (int.TryParse(users.GetUserId(context.User), out var viewerId))
        {
            var blocked = db.BlockedInEitherDirection(viewerId);
            owners = owners.Where(u => !blocked.Contains(u.Id));
        }

        var key = await owners.Select(u => u.AvatarKey).SingleOrDefaultAsync(ct);
        var stream = key is null ? null : await storage.OpenReadAsync(key);
        return stream is null ? Results.NotFound() : Results.Stream(stream, "image/webp");
    }

    private static async Task<IResult> UploadAvatar(IFormFileCollection files, ClaimsPrincipal principal,
        UserManager<AppUser> users, AppDbContext db, IImageStorageService storage,
        ILogger<ImageStorageService> logger, CancellationToken ct)
    {
        if (files.Count != 1 || files["image"] is not { } image)
        {
            return InvalidImage("Choose exactly one image.");
        }

        if (image.Length > ImageProcessor.MaxFileBytes)
        {
            return Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Image exceeds 5 MiB.");
        }

        var user = await users.GetUserAsync(principal);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        using var output = new MemoryStream();
        try
        {
            await ImageProcessor.WriteWebpAsync(image, ImagePurpose.Avatar, output, ct);
        }
        catch (ImageValidationException ex)
        {
            return InvalidImage(ex.Message);
        }

        output.Position = 0;
        var key = await storage.SaveAsync(output, ".webp", ct);
        return await ChangeAvatar(user, key, db, storage, logger, ct);
    }

    private static async Task<IResult> RemoveAvatar(ClaimsPrincipal principal, UserManager<AppUser> users,
        AppDbContext db, IImageStorageService storage, ILogger<ImageStorageService> logger, CancellationToken ct)
    {
        var user = await users.GetUserAsync(principal);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        return user.AvatarKey is null
            ? Results.NoContent()
            : await ChangeAvatar(user, null, db, storage, logger, ct);
    }

    private static async Task<IResult> ChangeAvatar(AppUser user, string? newKey, AppDbContext db,
        IImageStorageService storage, ILogger<ImageStorageService> logger, CancellationToken ct)
    {
        var oldKey = user.AvatarKey;
        // Rotate Identity's concurrency stamp so a concurrent profile save cannot restore a deleted key.
        user.AvatarKey = newKey;
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            await DeleteUnused(newKey, storage, logger);
            return Results.Conflict();
        }
        catch (Exception ex)
        {
            // The database may have committed. Keep both files until the saved key can be verified.
            logger.LogWarning(ex, "Avatar save outcome unknown for user {UserId}. Skipping file cleanup.", user.Id);
            throw;
        }

        await DeleteUnused(oldKey, storage, logger);
        return Results.NoContent();
    }

    private static async Task DeleteUnused(string? key, IImageStorageService storage, ILogger logger)
    {
        if (key is null)
        {
            return;
        }

        try
        {
            await storage.DeleteAsync(key);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not delete unused avatar {Key}", key);
        }
    }

    private static IResult InvalidImage(string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { ["image"] = [message] });
}
