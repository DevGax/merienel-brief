using MerienelBrief.Domain.Audit;
using MerienelBrief.Infrastructure.Identity;

namespace MerienelBrief.Api.Auth;

internal static class AuditActors
{
    /// <summary>Usuario autenticado, su rol de mayor nivel, IP real (tras <c>UseForwardedHeaders</c>) y correlación.</summary>
    public static AuditActor ToAuditActor(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var user = context.User;
        var role = user.IsInRole(SystemRoles.Admin) ? SystemRoles.Admin
            : user.IsInRole(SystemRoles.Editor) ? SystemRoles.Editor
            : SystemRoles.Reader;
        return new AuditActor(user.GetUserId(), role, context.Connection.RemoteIpAddress?.ToString(), context.TraceIdentifier);
    }
}
