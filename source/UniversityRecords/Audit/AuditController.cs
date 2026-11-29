using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniversityRecords.Data;

namespace UniversityRecords.Audit;

public sealed record AuditRow(DateTimeOffset Timestamp, Guid? Actor, string? Role, string Event,
    string TargetType, Guid? Target, string Result, string Detail, Guid RequestId);
public sealed record AuditPage(IReadOnlyList<AuditRow> Rows, int Page, int Size, bool HasNext, string? Type, string? Result);
public sealed record RolePolicyRow(string Role, int EnabledMemberships);

[Authorize(Roles = RoleCodes.Auditor)]
public sealed class AuditController(RecordsDb database) : Controller
{
    [HttpGet("/audit/logs")]
    public async Task<IActionResult> Logs(CancellationToken cancellation, string? type, string? result,
        int page = 0, int size = 20)
    {
        type = string.IsNullOrEmpty(type) ? null : type;
        result = string.IsNullOrEmpty(result) ? null : result;
        if (!ModelState.IsValid || page is < 0 or > 10_000 || size is < 1 or > 100
            || (type is not null && !Enum.GetNames<AuditKind>().Contains(type, StringComparer.Ordinal))
            || (result is not null && result is not ("SUCCESS" or "DENIED")))
            return BadRequest();

        var entries = database.AuditEvents.AsNoTracking();
        if (type is not null)
            entries = entries.Where(x => x.EventType == type);
        if (result is not null)
            entries = entries.Where(x => x.Result == result);

        var rows = await entries.OrderByDescending(x => x.OccurredAt).ThenByDescending(x => x.Id)
            .Skip(page * size).Take(size + 1)
            .Select(x => new AuditRow(x.OccurredAt, x.ActorUserId, x.ActiveRole, x.EventType,
                x.TargetType, x.TargetId, x.Result, x.DetailCode, x.RequestId)).ToListAsync(cancellation);
        return View(new AuditPage(rows.Take(size).ToArray(), page, size, rows.Count > size, type, result));
    }

    [HttpGet("/audit/policy")]
    public async Task<IActionResult> Policy(CancellationToken cancellation)
    {
        var roles = await database.Roles.OrderBy(x => x.Code).Select(role => new RolePolicyRow(role.Code,
            database.AccountRoles.Count(membership => membership.RoleCode == role.Code &&
                database.Accounts.Any(account => account.Id == membership.UserId && account.Enabled))))
            .ToListAsync(cancellation);
        return View(roles);
    }
}
