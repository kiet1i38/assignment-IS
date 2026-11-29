using Microsoft.EntityFrameworkCore;
using UniversityRecords.Data;
using UniversityRecords.Identity;

namespace UniversityRecords.Audit;

public enum AuditKind
{
    LOGIN_SUCCESS, LOGIN_FAILURE, LOGOUT, USER_CREATED, USER_DISABLED,
    ROLE_ASSIGNED, ROLE_REMOVED, GRADE_CREATED, GRADE_UPDATED,
    GRADE_WRITE_REJECTED, RECORD_ACCESS_REJECTED
}

public sealed class AuditWriter(RecordsDb database)
{
    public void StageSuccess(Guid requestId, AuditKind kind, Guid actorUserId, string? role,
        string targetType, Guid? targetId, string detail, string occurrence = "ONCE")
    {
        database.AuditEvents.Add(new AuditEvent
        {
            Id = Guid.NewGuid(),
            OccurredAt = DateTimeOffset.UtcNow,
            ActorUserId = actorUserId,
            ActiveRole = role,
            EventType = kind.ToString(),
            TargetType = targetType,
            TargetId = targetId,
            Result = "SUCCESS",
            DetailCode = detail,
            RequestId = requestId,
            Occurrence = occurrence
        });
    }

    public Task<int> AppendOnceAsync(Guid requestId, AuditKind kind, Guid? actorId, string? role,
        string targetType, Guid? targetId, string detail, CancellationToken cancellation)
    {
        var denied = kind is AuditKind.LOGIN_FAILURE or AuditKind.GRADE_WRITE_REJECTED
            or AuditKind.RECORD_ACCESS_REJECTED;
        var result = denied ? "DENIED" : "SUCCESS";

        return database.Database.ExecuteSqlAsync($"""
            INSERT INTO urs.audit_logs
              (id, occurred_at, actor_user_id, active_role, event_type, target_type, target_id,
               result, detail_code, request_id, occurrence)
            VALUES
              ({Guid.NewGuid()}, {DateTimeOffset.UtcNow}, {actorId}, {role}, {kind.ToString()},
               {targetType}, {targetId}, {result}, {detail}, {requestId}, 'ONCE')
            ON CONFLICT (request_id, event_type, occurrence) DO NOTHING
            """, cancellation);
    }

    public static Guid RequestId(HttpContext context) => Guid.Parse(context.TraceIdentifier);
}
