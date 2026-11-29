using System.ComponentModel.DataAnnotations;

namespace UniversityRecords.Academic;

public sealed record CourseRow(Guid Id, string Code, string Title);
public sealed record RosterRow(Guid StudentId, string Code, string Name, Guid EnrollmentId,
    string Status, decimal? Score, long? Version);
public sealed record CourseRoster(CourseRow Course, IReadOnlyList<RosterRow> Students);
public sealed record StudentRow(Guid Id, string Code, string Name);
public sealed record StudentView(Guid Id, string Code, string Name, string? Email, string? Phone,
    string? Address, long Version, IReadOnlyList<CourseRow> Courses);
public sealed record EnrollmentRow(Guid Id, Guid CourseId, string Code, string Title, string Status, long Version);
public sealed record GradeRow(Guid EnrollmentId, string CourseCode, decimal Score);
public sealed record AccountChoice(Guid Id, string Username);
public sealed record SelectionPage<T>(IReadOnlyList<T> Items, int Page, int Size, bool HasNext);
public sealed record StudentPage(SelectionPage<StudentRow> Students, IReadOnlyList<AccountChoice> Accounts);
public sealed record StudentEnrollments(Guid Id, IReadOnlyList<EnrollmentRow> Enrollments);
public sealed record StudentGrades(Guid Id, IReadOnlyList<GradeRow> Grades);

public class ContactFields
{
    [StringLength(254), EmailAddress] public string? Email { get; init; }
    [StringLength(32)] public string? Phone { get; init; }
    [StringLength(255)] public string? Address { get; init; }
}

public class ContactForm : ContactFields
{
    [Required, Range(0, long.MaxValue)] public long? Version { get; init; }
}

public sealed class CreateStudentForm : ContactFields
{
    [Required] public Guid? UserId { get; init; }
    [Required, StringLength(32)] public string StudentCode { get; init; } = "";
    [Required, StringLength(120)] public string FullName { get; init; } = "";
}

public sealed class UpdateStudentForm : ContactForm
{
    [Required, StringLength(120)] public string FullName { get; init; } = "";
}

public sealed class CreateEnrollmentForm
{
    [Required] public Guid? StudentId { get; init; }
    [Required] public Guid? CourseId { get; init; }
}

public sealed class EnrollmentStatusForm
{
    [Required] public string Status { get; init; } = "";
    [Required, Range(0, long.MaxValue)] public long? Version { get; init; }
}
