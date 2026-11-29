using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using UniversityRecords.Audit;
using UniversityRecords.Web;

namespace UniversityRecords.Identity;

public sealed class LoginForm
{
    [Required, StringLength(64)]
    public string Username { get; init; } = "";

    [Required, StringLength(256)]
    public string Password { get; init; } = "";
}

public sealed class RoleForm
{
    [Required, StringLength(32)]
    public string Role { get; init; } = "";
}

public sealed class AuthController(LoginService login, RoleSelection selection, AuditWriter audit) : Controller
{
    [HttpGet("/login"), AllowAnonymous]
    public IActionResult LoginPage() => View("Login");

    [HttpPost("/login"), AllowAnonymous, EnableRateLimiting("login"), FormFields("username", "password")]
    public async Task<IActionResult> SignIn([FromForm] LoginForm form, CancellationToken cancellation)
    {
        var prior = SessionIdentity.Actor(HttpContext)?.SessionId;
        var requestId = AuditWriter.RequestId(HttpContext);
        var attempt = ModelState.IsValid
            ? await login.SignInAsync(form.Username, form.Password, prior, requestId, cancellation)
            : new LoginAttempt(null, null, "INVALID_INPUT");
        if (attempt.Session is not { } session)
        {
            await audit.AppendOnceAsync(requestId, AuditKind.LOGIN_FAILURE, attempt.UserId, null,
                "AUTH", attempt.UserId, attempt.Detail, cancellation);
            Response.StatusCode = StatusCodes.Status400BadRequest;
            ViewData["Failed"] = true;
            return View("Login");
        }

        await SessionIdentity.IssueAsync(HttpContext, session);
        return FormResults.SeeOther(Response, session.ActiveRole is null ? "/auth/role" : "/dashboard");
    }

    [HttpGet("/auth/role")]
    public async Task<IActionResult> Roles(CancellationToken cancellation) =>
        View("Roles", await selection.ListAsync(SessionIdentity.Actor(HttpContext)!, cancellation));

    [HttpPost("/auth/role"), FormFields("role")]
    public async Task<IActionResult> ChooseRole([FromForm] RoleForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid)
            return BadRequest();
        var session = await selection.SelectAsync(SessionIdentity.Actor(HttpContext)!, form.Role, cancellation);
        if (session is null)
            return Forbid();

        await SessionIdentity.IssueAsync(HttpContext, session);
        return FormResults.SeeOther(Response, "/dashboard");
    }

    [HttpPost("/logout"), FormFields]
    public async Task<IActionResult> Logout(CancellationToken cancellation)
    {
        var actor = SessionIdentity.Actor(HttpContext)!;
        await selection.RevokeAsync(actor, cancellation);
        await HttpContext.SignOutAsync(SessionIdentity.Scheme);
        await audit.AppendOnceAsync(AuditWriter.RequestId(HttpContext), AuditKind.LOGOUT, actor.UserId,
            actor.Role, "ACCOUNT", actor.UserId, "SESSION_REVOKED", cancellation);
        return FormResults.SeeOther(Response, "/login");
    }

    [HttpGet("/dashboard")]
    public IActionResult Dashboard()
    {
        var role = SessionIdentity.Actor(HttpContext)?.Role;
        return role is null ? Redirect("/auth/role") : View("Dashboard", role);
    }
}
