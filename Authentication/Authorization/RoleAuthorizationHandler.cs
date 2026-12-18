using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;

namespace Authentication.Authorization;

/// <summary>Look up current membership by the verified account ID.</summary>
/// <remarks>Implementations manage their own timeouts and cancellation.</remarks>
public interface IRoleLookup
{
    Task<IReadOnlyCollection<string>> GetRolesAsync(string subject);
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

        var roles = await lookup.GetRolesAsync(subject);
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
