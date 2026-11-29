using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using UniversityRecords.Data;

namespace UniversityRecords.Identity;

public sealed class Passwords
{
    private readonly PasswordHasher<Account> hasher = DatabaseInitializer.PasswordHasher();
    private readonly Account unknown;

    public Passwords()
    {
        unknown = new Account { Username = "unknown", PasswordHash = "" };
        unknown.PasswordHash = hasher.HashPassword(unknown, Guid.NewGuid().ToString());
    }

    public string Hash(Account account, string password) => hasher.HashPassword(account, password);

    public PasswordVerificationResult Verify(Account? account, string password)
    {
        var subject = account ?? unknown;
        return hasher.VerifyHashedPassword(subject, subject.PasswordHash, password);
    }
}

public sealed class LoginService(RecordsDb database, Passwords passwords)
{
    public static DateTimeOffset SessionExpiry() => DateTimeOffset.UtcNow.AddMinutes(30);

    public static string NormalizeUsername(string value) => value.Trim().ToLowerInvariant();

    public static bool ValidUsername(string value) =>
        value.Length is >= 3 and <= 64 &&
        value.All(character => char.IsAsciiLetterLower(character) ||
            char.IsAsciiDigit(character) || character is '.' or '_' or '-');

    public async Task<LoginSession?> SignInAsync(string username, string password, Guid? priorSession, CancellationToken cancellation)
    {
        var normalized = NormalizeUsername(username);
        var user = ValidUsername(normalized)
            ? await database.Accounts.AsNoTracking().SingleOrDefaultAsync(x => x.Username == normalized, cancellation)
            : null;
        var verification = passwords.Verify(user, password);
        if (user is null || !user.Enabled || verification == PasswordVerificationResult.Failed)
            return null;

        await using var transaction = await database.Database.BeginTransactionAsync(cancellation);
        var current = (await database.Accounts.FromSql(
            $"SELECT * FROM urs.users WHERE id = {user.Id} FOR UPDATE").ToListAsync(cancellation)).SingleOrDefault();
        if (current is null || !current.Enabled || current.PasswordHash != user.PasswordHash)
            return null;

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
            current.PasswordHash = passwords.Hash(current, password);
        if (priorSession is Guid previous)
            await database.Sessions.Where(x => x.Id == previous).ExecuteDeleteAsync(cancellation);

        var roles = await database.AccountRoles.Where(x => x.UserId == current.Id)
            .OrderBy(x => x.RoleCode).Select(x => x.RoleCode).Take(2).ToListAsync(cancellation);
        var session = new LoginSession
        {
            Id = Guid.NewGuid(),
            UserId = current.Id,
            ActiveRole = roles.Count == 1 ? roles[0] : null,
            ExpiresAt = SessionExpiry()
        };
        database.Sessions.Add(session);
        await database.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return session;
    }
}
