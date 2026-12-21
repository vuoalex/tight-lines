using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TightLines.Core.Enums;
using TightLines.Core.Posts;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using TightLines.Web.Dtos;
using TightLines.Web.Services;

namespace TightLines.Web.Endpoints;

public static class PostEndpoints
{
    private sealed record WriteRequest(ClaimsPrincipal User, AppDbContext Db, IImageStorageService Storage,
        ILogger<Post> Logger, CancellationToken Ct)
    {
        public int AuthorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        public IQueryable<Post> EditablePosts => Db.Posts.Where(p =>
            p.AuthorId == AuthorId && p.ModerationStatus == ModerationStatus.Active);
    }

    public static RouteGroupBuilder MapPostEndpoints(this IEndpointRouteBuilder app)
    {
        var posts = app.MapGroup("/api/posts").WithTags("Posts");
        posts.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        posts.MapGet("/{id:int}", GetPost);
        posts.MapGet("/{id:int}/image", GetImage);
        posts.MapPost("/", (IFormCollection form, [AsParameters] WriteRequest request) =>
            Save(null, form, request)).Accepts<IFormCollection>("multipart/form-data").RequireAuthorization();
        posts.MapPut("/{id:int}", (int id, IFormCollection form, [AsParameters] WriteRequest request) =>
            Save(id, form, request)).Accepts<IFormCollection>("multipart/form-data").RequireAuthorization();
        posts.MapDelete("/{id:int}", Delete).RequireAuthorization();
        return posts;
    }

    private static int? ViewerId(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private static async Task<IResult> GetPost(int id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var viewerId = ViewerId(user);
        var result = await db.VisiblePosts(viewerId).AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new { Post = p, Author = new SocialUser(p.AuthorId, p.Author.UserName!, p.Author.DisplayName) })
            .SingleOrDefaultAsync(ct);

        return result is null ? Missing() :
            Results.Ok(ToResponse(result.Post, result.Author, result.Post.AuthorId == viewerId));
    }

    private static async Task<IResult> GetImage(int id, ClaimsPrincipal user, AppDbContext db,
        IImageStorageService storage, CancellationToken ct)
    {
        var key = await db.VisiblePosts(ViewerId(user)).Where(p => p.Id == id)
            .Select(p => p.ImageKey).SingleOrDefaultAsync(ct);
        var stream = key is null ? null : await storage.OpenReadAsync(key);
        return stream is null ? Missing() : Results.Stream(stream, "image/webp");
    }

    private static async Task<IResult> Save(int? id, IFormCollection form, WriteRequest request)
    {
        var db = request.Db;
        var ct = request.Ct;
        Post? existing = null;
        if (id is not null)
        {
            existing = await request.EditablePosts.SingleOrDefaultAsync(p => p.Id == id, ct);
            if (existing is null)
            {
                return Missing();
            }
        }

        var errors = new Dictionary<string, string[]>();
        var input = PostForm.Read(form, existing, errors);
        if (existing is not null && input.Version > 0 && input.Version != existing.Version)
        {
            return Stale();
        }
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }
        if (input.Image?.Length > ImageProcessor.MaxFileBytes)
        {
            return Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Image exceeds 5 MiB.");
        }

        var author = await db.Users.Where(u => u.Id == request.AuthorId)
            .Select(u => new SocialUser(u.Id, u.UserName!, u.DisplayName)).SingleOrDefaultAsync(ct);
        if (author is null)
        {
            return Results.Unauthorized();
        }

        var post = existing ?? new Post { AuthorId = author.Id };
        var oldKey = post.ImageKey;
        post.ImageReviewStatus = existing is null
            ? ImageReviewRules.ForCreate(input.Visibility, input.Image is not null)
            : ImageReviewRules.ForEdit(existing.State, input.Visibility, input.ImageAction);
        post.Text = input.Text;
        post.Visibility = input.Visibility;
        post.Species = input.Species;
        post.Weight = input.Weight;
        post.Location = input.Location;
        post.CatchDate = input.CatchDate;
        post.ImageAltText = input.ImageAltText;
        if (existing is null)
        {
            db.Posts.Add(post);
        }
        else
        {
            post.UpdatedAt = DateTimeOffset.UtcNow;
            post.Version++;
        }

        if (input.Image is not null)
        {
            try
            {
                post.ImageKey = await request.Storage.SaveWebpAsync(input.Image, ImagePurpose.Catch, ct);
            }
            catch (ImageValidationException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["image"] = [ex.Message] });
            }
        }
        else if (input.ImageAction == ImageAction.Remove)
        {
            post.ImageKey = null;
        }

        var failure = await Commit(request, post, oldKey, post.ImageKey);
        if (failure is not null)
        {
            return failure;
        }

        var response = ToResponse(post, author, true);
        return existing is null ? Results.Created($"/api/posts/{post.Id}", response) : Results.Ok(response);
    }

    private static async Task<IResult> Delete(int id, int? version, [AsParameters] WriteRequest request)
    {
        var post = await request.EditablePosts.SingleOrDefaultAsync(p => p.Id == id, request.Ct);
        if (post is null)
        {
            return Missing();
        }
        if (version is null or < 1)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["version"] = ["A positive post version is required."],
            });
        }
        if (post.Version != version)
        {
            return Stale();
        }

        request.Db.Posts.Remove(post);
        return await Commit(request, post, post.ImageKey, null) ?? Results.NoContent();
    }

    // EF includes the original version in UPDATE and DELETE, including during a slow photo upload.
    private static async Task<IResult?> Commit(WriteRequest request, Post post, string? oldKey, string? newKey)
    {
        var replacement = newKey != oldKey ? newKey : null;
        try
        {
            await request.Db.SaveChangesAsync(request.Ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            await request.Storage.DeleteUnusedAsync(replacement, request.Logger);
            return await request.EditablePosts.AnyAsync(p => p.Id == post.Id, request.Ct) ? Stale() : Missing();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException)
        {
            // PostgreSQL rejected the statement, so the new file was never referenced.
            await request.Storage.DeleteUnusedAsync(replacement, request.Logger);
            throw;
        }
        catch (Exception ex)
        {
            request.Logger.LogWarning(ex, "Post save outcome unknown for post {Id}. Skipping file cleanup.", post.Id);
            throw;
        }

        if (oldKey != newKey)
        {
            await request.Storage.DeleteUnusedAsync(oldKey, request.Logger);
        }
        return null;
    }

    private static PostResponse ToResponse(Post post, SocialUser author, bool owner) =>
        new(post.Id, author, owner, post.Text, post.Visibility, post.Species, post.Weight, post.Location,
            post.CatchDate, post.ImageKey is null ? null : $"/api/posts/{post.Id}/image", post.ImageAltText,
            post.CreatedAt, post.UpdatedAt, owner ? post.Version : null, owner ? post.ImageReviewStatus : null);

    private static IResult Missing() => Results.Problem(statusCode: 404, title: "Post not found.");
    private static IResult Stale() => Results.Problem(statusCode: 409, title: "This post changed. Reload before saving.");
}
