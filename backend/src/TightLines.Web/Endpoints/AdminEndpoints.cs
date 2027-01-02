using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using TightLines.Core.Enums;
using TightLines.Core.Moderation;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Endpoints;

internal sealed record AdminRequest(ClaimsPrincipal User, AppDbContext Db, UserManager<AppUser> Users, CancellationToken Ct);
internal sealed record DecisionRequest(int? Version, string? Reason, string? Note);

public static class AdminEndpoints
{
    internal const int PageSize = 20;

    public static RouteGroupBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin")
            .WithTags("Admin")
            .WithNoStore()
            .RequireAuthorization(AuthPolicies.Admin);

        group.MapGet("/ping", () => TypedResults.NoContent());
        group.MapAdminPhotoEndpoints();
        group.MapAdminReportEndpoints();
        group.MapAdminHistoryEndpoints();
        return group;
    }

    internal static IResult? SetReason(ModerationAction action, DecisionRequest? body)
    {
        if (!Enum.TryParse<ModerationReason>(body?.Reason, out var reason) || Enum.GetName(reason) != body.Reason ||
            !ModerationRules.IsValidReason(reason, photoRejection: action.Kind == ModerationActionKind.RejectPhoto))
        {
            return Invalid("reason", "Choose a reason for this decision.");
        }
        if (!ModerationRules.TryNormalizeNote(reason, body.Note, out var note))
        {
            return Invalid("note", string.IsNullOrWhiteSpace(body.Note)
                ? "Please explain why you chose Other."
                : $"Use at most {ModerationRules.MaxNoteLength} characters.");
        }
        action.Reason = reason;
        action.Note = note;
        return null;
    }

    internal static IResult? CheckVersion(Post post, DecisionRequest? body)
    {
        if (body?.Version is null or < 1) return Invalid("version", "Supply the reviewed post version.");
        return post.Version == body.Version ? null : Stale();
    }

    internal static IResult Stale() =>
        Results.Problem(statusCode: 409, title: "This item has changed. Refresh before deciding.");

    private static IResult Invalid(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
