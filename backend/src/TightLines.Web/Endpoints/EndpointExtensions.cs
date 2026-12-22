using System.Security.Claims;

namespace TightLines.Web.Endpoints;

internal static class EndpointExtensions
{
    /// <summary>The signed-in member's ID, or null for a guest.</summary>
    public static int? ViewerId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    /// <summary>Access can change between requests, so browsers must not reuse these responses.</summary>
    public static RouteGroupBuilder WithNoStore(this RouteGroupBuilder group) =>
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
}
