using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace UniversityRecords.Data;

public sealed class RecordsDb(DbContextOptions<RecordsDb> options) : DbContext(options)
{
    public const string Schema = "urs";

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<AccountRole> AccountRoles => Set<AccountRole>();
    public DbSet<LoginSession> Sessions => Set<LoginSession>();
    public DbSet<StudentProfile> Students => Set<StudentProfile>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CourseLecturer> CourseLecturers => Set<CourseLecturer>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<Grade> Grades => Set<Grade>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema(Schema);

        var role = model.Entity<Role>();
        role.ToTable("roles", table => table.HasCheckConstraint("role_code",
            "code IN ('STUDENT','LECTURER','REGISTRAR','SECURITY_AUDITOR','SYSTEM_ADMINISTRATOR')"));
        role.HasKey(x => x.Code);
        role.Property(x => x.Code).HasMaxLength(32);

        var account = model.Entity<Account>();
        account.ToTable("users", table =>
        {
            table.HasCheckConstraint("normalized_username", "username = lower(btrim(username)) AND length(username) >= 3");
            table.HasCheckConstraint("password_hash_length", "length(password_hash) BETWEEN 20 AND 512");
        });
        account.Property(x => x.Username).HasMaxLength(64);
        account.HasIndex(x => x.Username).IsUnique();

        var membership = model.Entity<AccountRole>();
        membership.ToTable("user_roles");
        membership.HasKey(x => new { x.UserId, x.RoleCode });
        membership.HasOne<Account>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        membership.HasOne<Role>().WithMany().HasForeignKey(x => x.RoleCode).OnDelete(DeleteBehavior.Restrict);

        var session = model.Entity<LoginSession>();
        session.ToTable("sessions");
        session.HasOne<Account>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        session.HasOne<Role>().WithMany().HasForeignKey(x => x.ActiveRole).OnDelete(DeleteBehavior.Restrict);
        session.HasIndex(x => x.ExpiresAt);

        var student = model.Entity<StudentProfile>();
        student.ToTable("student_profiles", table =>
        {
            table.HasCheckConstraint("student_required_fields", "length(btrim(student_code)) > 0 AND length(btrim(full_name)) > 0");
            table.HasCheckConstraint("student_version", "version >= 0");
        });
        student.HasOne<Account>().WithOne().HasForeignKey<StudentProfile>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        student.HasIndex(x => x.StudentCode).IsUnique();
        student.Property(x => x.StudentCode).HasMaxLength(32);
        student.Property(x => x.FullName).HasMaxLength(120);
        student.Property(x => x.Email).HasMaxLength(254);
        student.Property(x => x.Phone).HasMaxLength(32);
        student.Property(x => x.Address).HasMaxLength(255);
        student.Property(x => x.Version).IsConcurrencyToken();

        var course = model.Entity<Course>();
        course.ToTable("courses");
        course.Property(x => x.CourseCode).HasMaxLength(32);
        course.Property(x => x.Title).HasMaxLength(120);
        course.HasIndex(x => x.CourseCode).IsUnique();

        var assignment = model.Entity<CourseLecturer>();
        assignment.ToTable("course_lecturers");
        assignment.HasKey(x => new { x.CourseId, x.LecturerUserId });
        assignment.HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        assignment.HasOne<Account>().WithMany().HasForeignKey(x => x.LecturerUserId).OnDelete(DeleteBehavior.Restrict);

        var enrollment = model.Entity<Enrollment>();
        enrollment.ToTable("enrollments", table =>
        {
            table.HasCheckConstraint("enrollment_status", "status IN ('ACTIVE','WITHDRAWN')");
            table.HasCheckConstraint("enrollment_version", "version >= 0");
        });
        enrollment.HasOne<StudentProfile>().WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        enrollment.HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        enrollment.HasIndex(x => new { x.StudentId, x.CourseId }).IsUnique();
        enrollment.Property(x => x.Status).HasMaxLength(12);
        enrollment.Property(x => x.Version).IsConcurrencyToken();

        var grade = model.Entity<Grade>();
        grade.ToTable("grades", table =>
        {
            table.HasCheckConstraint("grade_score", "score BETWEEN 0 AND 10 AND scale(score) <= 2");
            table.HasCheckConstraint("grade_version", "version >= 0");
        });
        grade.HasKey(x => x.EnrollmentId);
        grade.HasOne<Enrollment>().WithOne().HasForeignKey<Grade>(x => x.EnrollmentId).OnDelete(DeleteBehavior.Restrict);
        grade.HasOne<Account>().WithMany().HasForeignKey(x => x.UpdatedBy).OnDelete(DeleteBehavior.Restrict);
        grade.Property(x => x.Score).HasColumnType("numeric");
        grade.Property(x => x.Version).IsConcurrencyToken();

        var audit = model.Entity<AuditEvent>();
        audit.ToTable("audit_logs", table =>
        {
            table.HasCheckConstraint("audit_event_type", "event_type IN ('LOGIN_SUCCESS','LOGIN_FAILURE','LOGOUT','USER_CREATED','USER_DISABLED','ROLE_ASSIGNED','ROLE_REMOVED','GRADE_CREATED','GRADE_UPDATED','GRADE_WRITE_REJECTED','RECORD_ACCESS_REJECTED')");
            table.HasCheckConstraint("audit_event_result", "result IN ('SUCCESS','DENIED') AND ((result = 'DENIED') = (event_type IN ('LOGIN_FAILURE','GRADE_WRITE_REJECTED','RECORD_ACCESS_REJECTED')))");
            table.HasCheckConstraint("audit_occurrence", "CASE WHEN event_type = 'ROLE_ASSIGNED' THEN occurrence IN ('STUDENT','LECTURER','REGISTRAR','SECURITY_AUDITOR','SYSTEM_ADMINISTRATOR') ELSE occurrence = 'ONCE' END");
        });
        audit.HasOne<Account>().WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        audit.HasOne<Role>().WithMany().HasForeignKey(x => x.ActiveRole).OnDelete(DeleteBehavior.Restrict);
        audit.HasIndex(x => new { x.RequestId, x.EventType, x.Occurrence }).IsUnique();
        audit.HasIndex(x => new { x.OccurredAt, x.Id });
        audit.Property(x => x.EventType).HasMaxLength(40);
        audit.Property(x => x.TargetType).HasMaxLength(32);
        audit.Property(x => x.Result).HasMaxLength(8);
        audit.Property(x => x.DetailCode).HasMaxLength(64);
        audit.Property(x => x.Occurrence).HasMaxLength(32);

        var guard = model.Entity<PolicyGuard>();
        guard.ToTable("policy_guard", table => table.HasCheckConstraint("singleton_guard", "id = 1"));
        guard.Property(x => x.Id).ValueGeneratedNever();

        foreach (var property in model.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties()))
            property.SetColumnName(JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name));
    }
}
