namespace UniversityRecords.Data;

public static class RoleCodes
{
    public const string Student = "STUDENT";
    public const string Lecturer = "LECTURER";
    public const string Registrar = "REGISTRAR";
    public const string Auditor = "SECURITY_AUDITOR";
    public const string Administrator = "SYSTEM_ADMINISTRATOR";

    public static IReadOnlyList<string> All { get; } =
        Array.AsReadOnly([Student, Lecturer, Registrar, Auditor, Administrator]);
}

public sealed class Account
{
    public Guid Id { get; init; }
    public required string Username { get; init; }
    public required string PasswordHash { get; set; }
    public bool Enabled { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class Role
{
    public required string Code { get; init; }
}

public sealed class AccountRole
{
    public Guid UserId { get; init; }
    public required string RoleCode { get; init; }
}

public sealed class LoginSession
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public string? ActiveRole { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
}

public sealed class StudentProfile
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string StudentCode { get; init; }
    public required string FullName { get; set; }
    public required string Email { get; set; }
    public required string Phone { get; set; }
    public required string Address { get; set; }
    public long Version { get; set; }
}

public sealed class Course
{
    public Guid Id { get; init; }
    public required string CourseCode { get; init; }
    public required string Title { get; init; }
}

public sealed class CourseLecturer
{
    public Guid CourseId { get; init; }
    public Guid LecturerUserId { get; init; }
}

public sealed class Enrollment
{
    public const string Active = "ACTIVE";
    public const string Withdrawn = "WITHDRAWN";

    public Guid Id { get; init; }
    public Guid StudentId { get; init; }
    public Guid CourseId { get; init; }
    public required string Status { get; set; }
    public long Version { get; set; }
}

public sealed class Grade
{
    public Guid EnrollmentId { get; init; }
    public decimal Score { get; set; }
    public Guid UpdatedBy { get; set; }
    public long Version { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class AuditEvent
{
    public Guid Id { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public Guid? ActorUserId { get; init; }
    public string? ActiveRole { get; init; }
    public required string EventType { get; init; }
    public required string TargetType { get; init; }
    public Guid? TargetId { get; init; }
    public required string Result { get; init; }
    public required string DetailCode { get; init; }
    public Guid RequestId { get; init; }
    public required string Occurrence { get; init; }
}

public sealed class PolicyGuard
{
    public short Id { get; init; }
}
