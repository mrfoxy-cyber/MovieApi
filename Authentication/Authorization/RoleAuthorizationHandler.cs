using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Http;

namespace Authentication.Authorization;

/// <summary>Look up current membership by the verified account ID.</summary>
public interface IRoleLookup
{
    Task<IReadOnlyCollection<string>> GetRolesAsync(string subject, CancellationToken cancellationToken);
}

/// <summary>Runs only for requirements such as [Authorize(Roles = "Admin")].</summary>
public sealed class RoleAuthorizationHandler(IRoleLookup lookup) : IAuthorizationHandler
{
    public async Task HandleAsync(AuthorizationHandlerContext context)
    {
        // Check all declared role requirements together, even if a token carried a stale role.
        var requirements = context.Requirements.OfType<RolesAuthorizationRequirement>().ToArray();
        if (requirements.Length == 0) return;

        var subject = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (context.User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(subject))
        {
            context.Fail();
            return;
        }

        if (context.Resource is not HttpContext httpContext)
        {
            context.Fail(new AuthorizationFailureReason(this, "Role authorization requires an HTTP request."));
            return;
        }

        var roles = await lookup.GetRolesAsync(subject, httpContext.RequestAborted);
        foreach (var requirement in requirements)
        {
            if (!requirement.AllowedRoles.Intersect(roles, StringComparer.Ordinal).Any())
            {
                context.Fail();
                return;
            }
            context.Succeed(requirement);
        }
    }
}
