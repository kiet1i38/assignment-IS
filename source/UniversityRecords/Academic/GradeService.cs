using System.Globalization;
using Microsoft.EntityFrameworkCore;
using UniversityRecords.Audit;
using UniversityRecords.Data;
using UniversityRecords.Identity;

namespace UniversityRecords.Academic;

public sealed record GradeOutcome(int Status, string Detail, bool RecordOutsideScope = false);

public sealed class GradeService(RecordsDb database, AcademicWriter academic, AuditWriter audit)
{
    public static bool TryScore(string input, out decimal score)
    {
        score = 0;
        var parts = input.Split('.', 3);
        return parts.Length <= 2 && parts.All(part => part.Length is >= 1 and <= 2 && part.All(char.IsAsciiDigit))
            && decimal.TryParse(input, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out score)
            && score is >= 0 and <= 10;
    }

    public async Task<GradeOutcome> SaveAsync(SessionActor actor, Guid enrollmentId, decimal score, bool create,
        long? version, Guid requestId, CancellationToken cancellation)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellation);
        if (actor.Role != RoleCodes.Lecturer || !await academic.LockActorAsync(actor, cancellation))
            return new(403, "ROLE_DENIED");

        var enrollment = await academic.LockEnrollmentAsync(enrollmentId, cancellation);
        if (enrollment is null || !await database.CourseLecturers.AnyAsync(x =>
                x.CourseId == enrollment.CourseId && x.LecturerUserId == actor.UserId, cancellation))
            return new(404, "OUT_OF_SCOPE", true);
        if (enrollment.Status != Enrollment.Active)
            return new(409, "ENROLLMENT_INACTIVE");

        var current = await database.Grades.SingleOrDefaultAsync(x => x.EnrollmentId == enrollmentId, cancellation);
        if (create)
        {
            if (current is not null)
                return new(409, "GRADE_EXISTS");
            current = new Grade { EnrollmentId = enrollmentId };
            database.Grades.Add(current);
        }
        else
        {
            if (current is null)
                return new(404, "GRADE_NOT_FOUND");
            if (current.Version != version)
                return new(409, "STALE_VERSION");
            current.Version++;
        }

        current.Score = score;
        current.UpdatedBy = actor.UserId;
        current.UpdatedAt = DateTimeOffset.UtcNow;
        audit.StageSuccess(requestId, create ? AuditKind.GRADE_CREATED : AuditKind.GRADE_UPDATED, actor.UserId,
            actor.Role, "ENROLLMENT", enrollmentId, create ? "CREATED" : "UPDATED");
        await database.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return new(303, "COMMITTED");
    }
}
