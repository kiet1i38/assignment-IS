using Microsoft.EntityFrameworkCore;
using Npgsql;
using UniversityRecords.Data;
using UniversityRecords.Identity;

namespace UniversityRecords.Academic;

public sealed class AcademicWriter(RecordsDb database)
{
    public async Task<(int Status, Guid? Id)> CreateStudentAsync(SessionActor actor, CreateStudentForm form,
        CancellationToken cancellation)
    {
        var targetId = form.UserId!.Value;
        await using var transaction = await database.Database.BeginTransactionAsync(cancellation);
        var valid = await database.Accounts.FromSql($"""
            SELECT * FROM urs.users WHERE id IN ({actor.UserId}, {targetId}) ORDER BY id FOR SHARE
            """).AsNoTracking().ToListAsync(cancellation);
        if (actor.Role != RoleCodes.Registrar || valid.All(a => a.Id != actor.UserId || !a.Enabled) ||
            !await HasRoleAsync(actor.UserId, RoleCodes.Registrar, cancellation))
            return (403, null);
        if (valid.All(a => a.Id != targetId || !a.Enabled) || !await HasRoleAsync(targetId, RoleCodes.Student, cancellation))
            return (400, null);
        if (string.IsNullOrWhiteSpace(form.StudentCode) || string.IsNullOrWhiteSpace(form.FullName))
            return (400, null);

        var profile = new StudentProfile
        {
            Id = Guid.NewGuid(), UserId = targetId, StudentCode = form.StudentCode.Trim(),
            FullName = form.FullName.Trim(), Email = form.Email ?? "", Phone = form.Phone ?? "",
            Address = form.Address ?? ""
        };
        database.Students.Add(profile);
        if (!await SaveAsync(cancellation))
            return (409, null);
        await transaction.CommitAsync(cancellation);
        return (303, profile.Id);
    }

    public async Task<int> UpdateProfileAsync(SessionActor actor, Guid id, ContactForm form, string? newName,
        CancellationToken cancellation)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellation);
        var mayAct = actor.Role == RoleCodes.Registrar || (newName is null && actor.Role == RoleCodes.Student);
        if (!mayAct || !await LockActorAsync(actor, cancellation))
            return 403;

        var profile = (await database.Students.FromSql($"SELECT * FROM urs.student_profiles WHERE id = {id} FOR UPDATE")
            .ToListAsync(cancellation)).SingleOrDefault();
        if (profile is null || (actor.Role == RoleCodes.Student && profile.UserId != actor.UserId))
            return 404;
        if (profile.Version != form.Version)
            return 409;

        if (newName is not null)
        {
            if (string.IsNullOrWhiteSpace(newName))
                return 400;
            profile.FullName = newName.Trim();
        }
        profile.Email = form.Email ?? "";
        profile.Phone = form.Phone ?? "";
        profile.Address = form.Address ?? "";
        profile.Version++;
        if (!await SaveAsync(cancellation))
            return 409;
        await transaction.CommitAsync(cancellation);
        return 303;
    }

    public async Task<int> CreateEnrollmentAsync(SessionActor actor, Guid studentId, Guid courseId,
        CancellationToken cancellation)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellation);
        if (actor.Role != RoleCodes.Registrar || !await LockActorAsync(actor, cancellation))
            return 403;
        if (!await database.Students.AnyAsync(x => x.Id == studentId, cancellation) ||
            !await database.Courses.AnyAsync(x => x.Id == courseId, cancellation))
            return 404;

        database.Enrollments.Add(new Enrollment
        {
            Id = Guid.NewGuid(), StudentId = studentId, CourseId = courseId, Status = Enrollment.Active
        });
        if (!await SaveAsync(cancellation))
            return 409;
        await transaction.CommitAsync(cancellation);
        return 303;
    }

    public async Task<(int Status, Guid? StudentId)> ChangeEnrollmentAsync(SessionActor actor, Guid id,
        EnrollmentStatusForm form, CancellationToken cancellation)
    {
        if (form.Status is not (Enrollment.Active or Enrollment.Withdrawn))
            return (400, null);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellation);
        if (actor.Role != RoleCodes.Registrar || !await LockActorAsync(actor, cancellation))
            return (403, null);
        var enrollment = await LockEnrollmentAsync(id, cancellation);
        if (enrollment is null)
            return (404, null);
        if (enrollment.Version != form.Version)
            return (409, null);

        enrollment.Status = form.Status;
        enrollment.Version++;
        if (!await SaveAsync(cancellation))
            return (409, null);
        await transaction.CommitAsync(cancellation);
        return (303, enrollment.StudentId);
    }

    internal async Task<bool> LockActorAsync(SessionActor actor, CancellationToken cancellation)
    {
        if (actor.Role is null)
            return false;
        var locked = (await database.Accounts.FromSql($"SELECT * FROM urs.users WHERE id = {actor.UserId} FOR SHARE")
            .AsNoTracking().ToListAsync(cancellation)).SingleOrDefault();
        return locked is { Enabled: true } && await HasRoleAsync(actor.UserId, actor.Role, cancellation);
    }

    internal async Task<Enrollment?> LockEnrollmentAsync(Guid id, CancellationToken cancellation) =>
        (await database.Enrollments.FromSql($"SELECT * FROM urs.enrollments WHERE id = {id} FOR UPDATE")
            .ToListAsync(cancellation)).SingleOrDefault();

    private Task<bool> HasRoleAsync(Guid userId, string role, CancellationToken cancellation) =>
        database.AccountRoles.AnyAsync(x => x.UserId == userId && x.RoleCode == role, cancellation);

    private async Task<bool> SaveAsync(CancellationToken cancellation)
    {
        try
        {
            await database.SaveChangesAsync(cancellation);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return false;
        }
    }
}
