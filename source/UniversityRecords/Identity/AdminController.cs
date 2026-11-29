using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniversityRecords.Audit;
using UniversityRecords.Data;
using UniversityRecords.Web;

namespace UniversityRecords.Identity;

public sealed class CreateAccountForm
{
    [Required, StringLength(64)]
    public string Username { get; init; } = "";

    [Required, StringLength(256, MinimumLength = 12)]
    public string Password { get; init; } = "";

    public string[] Roles { get; init; } = [];
}

[Authorize(Roles = RoleCodes.Administrator)]
public sealed class AdminController(AdminService accounts) : Controller
{
    [HttpGet("/admin/users")]
    public async Task<IActionResult> Users(int page, CancellationToken cancellation)
    {
        if (page is < 0 or > 10_000 || !ModelState.IsValid)
            return BadRequest();
        return View(await accounts.ListAsync(Actor, page, cancellation));
    }

    [HttpPost("/admin/users"), FormFields("username", "password", "roles")]
    public async Task<IActionResult> Create([FromForm] CreateAccountForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid)
            return BadRequest();
        return Result(await accounts.CreateAsync(Actor, form.Username, form.Password, form.Roles,
            AuditWriter.RequestId(HttpContext), cancellation));
    }

    [HttpPost("/admin/users/{id:guid}/disable"), FormFields]
    public Task<IActionResult> Disable(Guid id, CancellationToken cancellation) =>
        Change(id, AccountChange.Disable, null, cancellation);

    [HttpPost("/admin/users/{id:guid}/roles/add"), FormFields("role")]
    public Task<IActionResult> Grant(Guid id, [FromForm] RoleForm form, CancellationToken cancellation) =>
        Change(id, AccountChange.Grant, form.Role, cancellation);

    [HttpPost("/admin/users/{id:guid}/roles/remove"), FormFields("role")]
    public Task<IActionResult> Remove(Guid id, [FromForm] RoleForm form, CancellationToken cancellation) =>
        Change(id, AccountChange.Remove, form.Role, cancellation);

    private SessionActor Actor => SessionIdentity.Actor(HttpContext)!;

    private async Task<IActionResult> Change(Guid id, AccountChange change, string? role, CancellationToken cancellation)
    {
        if (!ModelState.IsValid)
            return BadRequest();
        return Result(await accounts.ChangeAsync(Actor, id, change, role,
            AuditWriter.RequestId(HttpContext), cancellation));
    }

    private IActionResult Result(int status) => status == 303
        ? FormResults.SeeOther(Response, "/admin/users")
        : StatusCode(status);
}
