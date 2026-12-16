using Microsoft.AspNetCore.Authorization;

namespace Sequis.Insurance.Api.Authorization;

public static class AuthorizationPolicies
{
    /// <summary>
    /// Public dashboard policy: anonymous visitors may read the dashboard, but an authenticated
    /// user without the Admin role is rejected with 403 (Section 1.1 of the specification).
    /// </summary>
    public const string DashboardAccess = "DashboardAccess";
}

public class DashboardAccessRequirement : IAuthorizationRequirement
{
}

public class DashboardAccessHandler : AuthorizationHandler<DashboardAccessRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        DashboardAccessRequirement requirement)
    {
        // Anonymous visitors: the dashboard is intentionally public (Section 5).
        if (context.User.Identity?.IsAuthenticated != true)
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        // Authenticated: only privileged users may consume the dashboard API.
        if (context.User.IsInRole(Domain.Entities.UserRoles.Admin))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
