using Microsoft.EntityFrameworkCore;
using UniversityRecords.Data;

namespace UniversityRecords.Identity;

public sealed class RoleSelection(RecordsDb database)
{
    public Task<List<string>> ListAsync(SessionActor actor, CancellationToken cancellation) =>
        database.AccountRoles.Where(x => x.UserId == actor.UserId)
            .OrderBy(x => x.RoleCode).Select(x => x.RoleCode).ToListAsync(cancellation);

    public async Task<LoginSession?> SelectAsync(SessionActor actor, string role, CancellationToken cancellation)
    {
        if (!RoleCodes.All.Contains(role, StringComparer.Ordinal))
            return null;

        await using var transaction = await database.Database.BeginTransactionAsync(cancellation);
        var account = (await database.Accounts.FromSql(
            $"SELECT * FROM urs.users WHERE id = {actor.UserId} FOR SHARE")
            .AsNoTracking().ToListAsync(cancellation)).SingleOrDefault();
        if (account is null || !account.Enabled || !await database.AccountRoles.AnyAsync(
                item => item.UserId == actor.UserId && item.RoleCode == role, cancellation))
            return null;

        var now = DateTimeOffset.UtcNow;
        var replaced = await database.Sessions.Where(x =>
            x.Id == actor.SessionId && x.UserId == actor.UserId && x.ExpiresAt > now)
            .ExecuteDeleteAsync(cancellation);
        if (replaced != 1)
            return null;

        var session = new LoginSession
        {
            Id = Guid.NewGuid(),
            UserId = actor.UserId,
            ActiveRole = role,
            ExpiresAt = LoginService.SessionExpiry()
        };
        database.Sessions.Add(session);
        await database.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return session;
    }

    public Task<int> RevokeAsync(SessionActor actor, CancellationToken cancellation) =>
        database.Sessions.Where(x => x.Id == actor.SessionId && x.UserId == actor.UserId)
            .ExecuteDeleteAsync(cancellation);
}
