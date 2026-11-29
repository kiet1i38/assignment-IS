using Microsoft.EntityFrameworkCore;
using UniversityRecords.Data;
using UniversityRecords.Identity;

namespace UniversityRecords.Academic;

public sealed class AcademicReader(RecordsDb database)
{
    public Task<Guid?> OwnProfileAsync(SessionActor actor, CancellationToken cancellation) =>
        database.Students.Where(x => x.UserId == actor.UserId).Select(x => (Guid?)x.Id)
            .SingleOrDefaultAsync(cancellation);

    public async Task<SelectionPage<CourseRow>> CoursesAsync(SessionActor actor, int page, int size,
        CancellationToken cancellation)
    {
        var visible = actor.Role switch
        {
            RoleCodes.Student => database.Courses.Where(course => database.Enrollments.Any(enrollment =>
                enrollment.CourseId == course.Id && database.Students.Any(student =>
                    student.Id == enrollment.StudentId && student.UserId == actor.UserId))),
            RoleCodes.Lecturer => database.Courses.Where(course => database.CourseLecturers.Any(assignment =>
                assignment.CourseId == course.Id && assignment.LecturerUserId == actor.UserId)),
            RoleCodes.Registrar => database.Courses,
            _ => database.Courses.Where(_ => false)
        };
        var rows = await visible.OrderBy(x => x.CourseCode).ThenBy(x => x.Id).Skip(page * size).Take(size + 1)
            .Select(x => new CourseRow(x.Id, x.CourseCode, x.Title)).ToListAsync(cancellation);
        return new SelectionPage<CourseRow>(rows.Take(size).ToArray(), page, size, rows.Count > size);
    }

    public async Task<StudentPage> StudentsAsync(int page, int size, CancellationToken cancellation)
    {
        var rows = await database.Students.OrderBy(x => x.StudentCode).ThenBy(x => x.Id)
            .Skip(page * size).Take(size + 1).Select(x => new StudentRow(x.Id, x.StudentCode, x.FullName))
            .ToListAsync(cancellation);
        var accounts = await database.Accounts.Where(user => user.Enabled &&
                database.AccountRoles.Any(role => role.UserId == user.Id && role.RoleCode == RoleCodes.Student) &&
                !database.Students.Any(student => student.UserId == user.Id))
            .OrderBy(x => x.Username).Take(100).Select(x => new AccountChoice(x.Id, x.Username))
            .ToListAsync(cancellation);
        return new StudentPage(new SelectionPage<StudentRow>(
            rows.Take(size).ToArray(), page, size, rows.Count > size), accounts);
    }

    public async Task<StudentView?> ProfileAsync(SessionActor actor, Guid id, CancellationToken cancellation)
    {
        var canViewContact = actor.Role is RoleCodes.Registrar or RoleCodes.Student;
        var profile = await VisibleStudents(actor).Where(x => x.Id == id)
            .Select(x => new StudentView(x.Id, x.StudentCode, x.FullName, canViewContact ? x.Email : null,
                canViewContact ? x.Phone : null, canViewContact ? x.Address : null,
                canViewContact ? x.Version : 0, Array.Empty<CourseRow>()))
            .SingleOrDefaultAsync(cancellation);
        return profile is not null && actor.Role == RoleCodes.Registrar
            ? profile with { Courses = (await CoursesAsync(actor, 0, 100, cancellation)).Items }
            : profile;
    }

    public async Task<StudentEnrollments?> EnrollmentsAsync(SessionActor actor, Guid id, CancellationToken cancellation)
    {
        if (!await VisibleStudents(actor).AnyAsync(x => x.Id == id, cancellation))
            return null;

        var rows = await (from enrollment in VisibleEnrollments(actor)
                          join course in database.Courses on enrollment.CourseId equals course.Id
                          where enrollment.StudentId == id
                          orderby course.CourseCode, enrollment.Id
                          select new EnrollmentRow(enrollment.Id, course.Id, course.CourseCode, course.Title,
                              enrollment.Status, enrollment.Version)).ToListAsync(cancellation);
        return new StudentEnrollments(id, rows);
    }

    public async Task<StudentGrades?> GradesAsync(SessionActor actor, Guid id, CancellationToken cancellation)
    {
        if (!await VisibleStudents(actor).AnyAsync(x => x.Id == id, cancellation))
            return null;

        var rows = await (from enrollment in VisibleEnrollments(actor)
                          join grade in database.Grades on enrollment.Id equals grade.EnrollmentId
                          join course in database.Courses on enrollment.CourseId equals course.Id
                          where enrollment.StudentId == id
                          orderby course.CourseCode, enrollment.Id
                          select new GradeRow(enrollment.Id, course.CourseCode, grade.Score)).ToListAsync(cancellation);
        return new StudentGrades(id, rows);
    }

    public async Task<CourseRoster?> RosterAsync(SessionActor actor, Guid id, CancellationToken cancellation)
    {
        var visible = database.Courses.Where(x => x.Id == id);
        if (actor.Role == RoleCodes.Lecturer)
            visible = visible.Where(x => database.CourseLecturers.Any(assignment =>
                assignment.CourseId == x.Id && assignment.LecturerUserId == actor.UserId));
        else if (actor.Role != RoleCodes.Registrar)
            return null;

        var course = await visible.Select(x => new CourseRow(x.Id, x.CourseCode, x.Title))
            .SingleOrDefaultAsync(cancellation);
        if (course is null)
            return null;

        var rows = await (from enrollment in database.Enrollments
                          join student in database.Students on enrollment.StudentId equals student.Id
                          join grade in database.Grades on enrollment.Id equals grade.EnrollmentId into grades
                          from grade in grades.DefaultIfEmpty()
                          where enrollment.CourseId == id
                          orderby student.StudentCode
                          select new RosterRow(student.Id, student.StudentCode, student.FullName, enrollment.Id,
                              enrollment.Status, grade == null ? null : grade.Score, grade == null ? null : grade.Version))
                         .ToListAsync(cancellation);
        return new CourseRoster(course, rows);
    }

    private IQueryable<StudentProfile> VisibleStudents(SessionActor actor) => actor.Role switch
    {
        RoleCodes.Student => database.Students.Where(x => x.UserId == actor.UserId),
        RoleCodes.Registrar => database.Students,
        RoleCodes.Lecturer => database.Students.Where(x => VisibleEnrollments(actor).Any(y => y.StudentId == x.Id)),
        _ => database.Students.Where(_ => false)
    };

    private IQueryable<Enrollment> VisibleEnrollments(SessionActor actor) => actor.Role switch
    {
        RoleCodes.Student => database.Enrollments.Where(x => database.Students.Any(student =>
            student.Id == x.StudentId && student.UserId == actor.UserId)),
        RoleCodes.Registrar => database.Enrollments,
        RoleCodes.Lecturer => database.Enrollments.Where(x => database.CourseLecturers.Any(assignment =>
            assignment.CourseId == x.CourseId && assignment.LecturerUserId == actor.UserId)),
        _ => database.Enrollments.Where(_ => false)
    };
}
