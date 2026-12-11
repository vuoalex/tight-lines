using TightLines.Web.Data;

namespace TightLines.Web.Endpoints;

public static class AdminEndpoints
{
    public static RouteGroupBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin")
            .WithTags("Admin")
            .RequireAuthorization(AuthPolicies.Admin);

        // Smoke check for the Admin role guard; the moderation feature extends this group.
        group.MapGet("/ping", () => TypedResults.NoContent());

        return group;
    }
}
