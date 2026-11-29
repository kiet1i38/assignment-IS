using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using UniversityRecords.Data;

namespace UniversityRecords.Identity;

public sealed record SessionActor(Guid SessionId, Guid UserId, string? Role);

public static class SessionIdentity
{
    public const string Scheme = CookieAuthenticationDefaults.AuthenticationScheme;

    public static SessionActor? Actor(HttpContext context) =>
        context.Items[typeof(SessionActor)] as SessionActor;

    public static Task IssueAsync(HttpContext context, LoginSession session) =>
        context.SignInAsync(Scheme,
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Sid, session.Id.ToString())], Scheme)),
            new AuthenticationProperties { ExpiresUtc = session.ExpiresAt });

    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var request = context.HttpContext;
        var database = request.RequestServices.GetRequiredService<RecordsDb>();
        var cancellation = request.RequestAborted;

        if (!Guid.TryParse(context.Principal?.FindFirstValue(ClaimTypes.Sid), out var id))
        {
            context.RejectPrincipal();
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var session = await (
            from entry in database.Sessions.AsNoTracking()
            join user in database.Accounts.AsNoTracking() on entry.UserId equals user.Id
            where entry.Id == id && entry.ExpiresAt > now && user.Enabled
            select entry).SingleOrDefaultAsync(cancellation);

        if (session is null)
        {
            context.RejectPrincipal();
            return;
        }

        var role = session.ActiveRole;
        if (role is not null && !await database.AccountRoles.AnyAsync(
                x => x.UserId == session.UserId && x.RoleCode == role, cancellation))
            role = null;

        request.Items[typeof(SessionActor)] = new SessionActor(session.Id, session.UserId, role);
        var claims = new List<Claim>
        {
            new(ClaimTypes.Sid, session.Id.ToString()),
            new(ClaimTypes.NameIdentifier, session.UserId.ToString())
        };
        if (role is not null)
            claims.Add(new Claim(ClaimTypes.Role, role));
        context.ReplacePrincipal(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme)));
    }
}
