using Microsoft.EntityFrameworkCore;
using Npgsql;
using UniversityRecords.Audit;
using UniversityRecords.Data;

namespace UniversityRecords.Identity;

public sealed record AccountSummary(Guid Id, string Username, bool Enabled, IReadOnlyList<string> Roles);
public sealed record AccountPage(IReadOnlyList<AccountSummary> Accounts, int Page, bool HasNext, Guid ActorId);
public enum AccountChange { Disable, Grant, Remove }

public sealed class AdminService(RecordsDb database, Passwords passwords, AuditWriter audit)
{
    public async Task<AccountPage> ListAsync(SessionActor actor, int page, CancellationToken cancellation)
    {
        const int size = 25;
        var rows = await database.Accounts.OrderBy(x => x.Username).Skip(page * size).Take(size + 1)
            .Select(x => new { x.Id, x.Username, x.Enabled }).ToListAsync(cancellation);
        var ids = rows.Select(x => x.Id).ToArray();
        var roles = await database.AccountRoles.Where(x => ids.Contains(x.UserId)).OrderBy(x => x.RoleCode)
            .ToListAsync(cancellation);
        var byUser = roles.ToLookup(x => x.UserId, x => x.RoleCode);
        return new AccountPage(rows.Take(size).Select(x =>
            new AccountSummary(x.Id, x.Username, x.Enabled, byUser[x.Id].ToArray())).ToArray(),
            page, rows.Count > size, actor.UserId);
    }

    public async Task<int> CreateAsync(SessionActor actor, string username, string password, string[] roles,
        Guid requestId, CancellationToken cancellation)
    {
        username = LoginService.NormalizeUsername(username);
        if (!LoginService.ValidUsername(username) || roles.Length > RoleCodes.All.Count ||
            roles.Distinct(StringComparer.Ordinal).Count() != roles.Length ||
            roles.Any(role => !RoleCodes.All.Contains(role, StringComparer.Ordinal)))
            return 400;

        var target = new Account { Id = Guid.NewGuid(), Username = username, PasswordHash = "",
            Enabled = true, CreatedAt = DateTimeOffset.UtcNow };
        target.PasswordHash = passwords.Hash(target, password);

        await using var transaction = await database.Database.BeginTransactionAsync(cancellation);
        if ((await LockAdminAsync(actor, actor.UserId, cancellation)) is null)
            return 403;

        database.Accounts.Add(target);
        audit.StageSuccess(requestId, AuditKind.USER_CREATED, actor.UserId, actor.Role, "ACCOUNT", target.Id, "CREATED");
        foreach (var role in roles)
        {
            database.AccountRoles.Add(new AccountRole { UserId = target.Id, RoleCode = role });
            audit.StageSuccess(requestId, AuditKind.ROLE_ASSIGNED, actor.UserId, actor.Role,
                "ACCOUNT", target.Id, "ROLE_" + role, role);
        }

        try
        {
            await database.SaveChangesAsync(cancellation);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return 409;
        }

        await transaction.CommitAsync(cancellation);
        return 303;
    }

    public async Task<int> ChangeAsync(SessionActor actor, Guid targetId, AccountChange change, string? role,
        Guid requestId, CancellationToken cancellation)
    {
        if (change != AccountChange.Disable && (role is null || !RoleCodes.All.Contains(role, StringComparer.Ordinal)))
            return 400;
        if (targetId == actor.UserId)
            return 403;

        await using var transaction = await database.Database.BeginTransactionAsync(cancellation);
        var accounts = await LockAdminAsync(actor, targetId, cancellation);
        if (accounts is null)
            return 403;
        var target = accounts.SingleOrDefault(x => x.Id == targetId);
        if (target is null)
            return 404;

        if (target.Enabled && (change == AccountChange.Disable || (change == AccountChange.Remove && role == RoleCodes.Administrator)))
        {
            var administrators = database.AccountRoles.Where(x => x.RoleCode == RoleCodes.Administrator);
            if (await administrators.AnyAsync(x => x.UserId == targetId, cancellation) &&
                !await database.Accounts.AnyAsync(x => x.Enabled && x.Id != targetId &&
                    administrators.Any(member => member.UserId == x.Id), cancellation))
                return 403;
        }

        AuditKind kind;
        string detail;
        switch (change)
        {
            case AccountChange.Disable:
                if (!target.Enabled)
                    return 409;
                target.Enabled = false;
                await database.Sessions.Where(x => x.UserId == targetId).ExecuteDeleteAsync(cancellation);
                kind = AuditKind.USER_DISABLED;
                detail = "DISABLED";
                break;
            case AccountChange.Grant:
                if (!target.Enabled || await database.AccountRoles.AnyAsync(x => x.UserId == targetId && x.RoleCode == role, cancellation))
                    return 409;
                database.AccountRoles.Add(new AccountRole { UserId = targetId, RoleCode = role! });
                kind = AuditKind.ROLE_ASSIGNED;
                detail = "ROLE_" + role;
                break;
            default:
                var removed = await database.AccountRoles.Where(x => x.UserId == targetId && x.RoleCode == role)
                    .ExecuteDeleteAsync(cancellation);
                if (removed == 0)
                    return 409;
                await database.Sessions.Where(x => x.UserId == targetId && x.ActiveRole == role)
                    .ExecuteUpdateAsync(set => set.SetProperty(x => x.ActiveRole, (string?)null), cancellation);
                kind = AuditKind.ROLE_REMOVED;
                detail = "ROLE_" + role;
                break;
        }

        audit.StageSuccess(requestId, kind, actor.UserId, actor.Role, "ACCOUNT", targetId,
            detail, kind == AuditKind.ROLE_ASSIGNED ? role! : "ONCE");
        await database.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return 303;
    }

    private async Task<List<Account>?> LockAdminAsync(SessionActor actor, Guid targetId, CancellationToken cancellation)
    {
        if (actor.Role != RoleCodes.Administrator)
            return null;

        var guard = await database.Database.SqlQuery<short>($"""
            SELECT id AS "Value" FROM urs.policy_guard WHERE id = 1 FOR UPDATE
            """).ToListAsync(cancellation);
        if (guard.Count != 1)
            throw new InvalidOperationException("The account policy guard is missing.");

        var accounts = await database.Accounts.FromSql($"""
            SELECT * FROM urs.users WHERE id IN ({actor.UserId}, {targetId}) ORDER BY id FOR UPDATE
            """).ToListAsync(cancellation);
        if (accounts.All(x => x.Id != actor.UserId || !x.Enabled) ||
            !await database.AccountRoles.AnyAsync(x => x.UserId == actor.UserId &&
                x.RoleCode == RoleCodes.Administrator, cancellation))
            return null;
        return accounts;
    }
}
