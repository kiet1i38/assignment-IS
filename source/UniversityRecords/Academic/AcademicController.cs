using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniversityRecords.Audit;
using UniversityRecords.Data;
using UniversityRecords.Identity;
using UniversityRecords.Web;

namespace UniversityRecords.Academic;

[Authorize]
public sealed class AcademicController(AcademicReader reader, AcademicWriter writer, AuditWriter audit) : Controller
{
    private const string Readers = RoleCodes.Student + "," + RoleCodes.Lecturer + "," + RoleCodes.Registrar;
    private const string ContactEditors = RoleCodes.Student + "," + RoleCodes.Registrar;
    private SessionActor Actor => SessionIdentity.Actor(HttpContext)!;

    [HttpGet("/students/me"), Authorize(Roles = RoleCodes.Student)]
    public async Task<IActionResult> Mine(CancellationToken cancellation) =>
        await reader.OwnProfileAsync(Actor, cancellation) is Guid id ? Redirect($"/students/{id}") : NotFound();

    [HttpGet("/courses"), Authorize(Roles = Readers)]
    public async Task<IActionResult> Courses(CancellationToken cancellation, int page = 0, int size = 20) =>
        ValidPage(page, size) ? View(await reader.CoursesAsync(Actor, page, size, cancellation)) : BadRequest();

    [HttpGet("/students"), Authorize(Roles = RoleCodes.Registrar)]
    public async Task<IActionResult> Students(CancellationToken cancellation, int page = 0, int size = 20) =>
        ValidPage(page, size) ? View(await reader.StudentsAsync(page, size, cancellation)) : BadRequest();

    [HttpGet("/students/{id:guid}"), Authorize(Roles = Readers), RecordRead("STUDENT")]
    public async Task<IActionResult> Profile(Guid id, CancellationToken cancellation) =>
        await reader.ProfileAsync(Actor, id, cancellation) is { } result
            ? View(result) : await RejectRecordAsync(id, cancellation);

    [HttpGet("/students/{id:guid}/enrollments"), Authorize(Roles = Readers), RecordRead("STUDENT")]
    public async Task<IActionResult> Enrollments(Guid id, CancellationToken cancellation) =>
        await reader.EnrollmentsAsync(Actor, id, cancellation) is { } result
            ? View(result) : await RejectRecordAsync(id, cancellation);

    [HttpGet("/students/{id:guid}/grades"), Authorize(Roles = Readers), RecordRead("STUDENT")]
    public async Task<IActionResult> Grades(Guid id, CancellationToken cancellation) =>
        await reader.GradesAsync(Actor, id, cancellation) is { } result
            ? View(result) : await RejectRecordAsync(id, cancellation);

    [HttpPost("/students/{id:guid}/contact"), Authorize(Roles = ContactEditors),
     FormFields("email", "phone", "address", "version")]
    public Task<IActionResult> Contact(Guid id, [FromForm] ContactForm form, CancellationToken cancellation) =>
        UpdateProfile(id, form, null, cancellation);

    [HttpPost("/students/{id:guid}/update"), Authorize(Roles = RoleCodes.Registrar),
     FormFields("fullName", "email", "phone", "address", "version")]
    public Task<IActionResult> Update(Guid id, [FromForm] UpdateStudentForm form, CancellationToken cancellation) =>
        UpdateProfile(id, form, form.FullName, cancellation);

    [HttpPost("/students"), Authorize(Roles = RoleCodes.Registrar),
     FormFields("userId", "studentCode", "fullName", "email", "phone", "address")]
    public async Task<IActionResult> CreateStudent([FromForm] CreateStudentForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid)
            return BadRequest();
        var (status, id) = await writer.CreateStudentAsync(Actor, form, cancellation);
        return Complete(status, $"/students/{id}");
    }

    [HttpPost("/enrollments"), Authorize(Roles = RoleCodes.Registrar), FormFields("studentId", "courseId")]
    public async Task<IActionResult> CreateEnrollment([FromForm] CreateEnrollmentForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid)
            return BadRequest();
        var status = await writer.CreateEnrollmentAsync(Actor, form.StudentId!.Value, form.CourseId!.Value, cancellation);
        return Complete(status, $"/students/{form.StudentId}/enrollments");
    }

    [HttpPost("/enrollments/{id:guid}/status"), Authorize(Roles = RoleCodes.Registrar), FormFields("status", "version")]
    public async Task<IActionResult> EnrollmentStatus(Guid id, [FromForm] EnrollmentStatusForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid)
            return BadRequest();
        var (status, studentId) = await writer.ChangeEnrollmentAsync(Actor, id, form, cancellation);
        return Complete(status, $"/students/{studentId}/enrollments");
    }

    private bool ValidPage(int page, int size) => ModelState.IsValid && page is >= 0 and <= 10_000 && size is >= 1 and <= 100;

    private async Task<IActionResult> UpdateProfile(Guid id, ContactForm form, string? name, CancellationToken cancellation)
    {
        if (!ModelState.IsValid)
            return BadRequest();
        var status = await writer.UpdateProfileAsync(Actor, id, form, name, cancellation);
        return status == 404 ? await RejectRecordAsync(id, cancellation) : Complete(status, $"/students/{id}");
    }

    private async Task<IActionResult> RejectRecordAsync(Guid id, CancellationToken cancellation)
    {
        await audit.AppendOnceAsync(AuditWriter.RequestId(HttpContext), AuditKind.RECORD_ACCESS_REJECTED,
            Actor.UserId, Actor.Role, "STUDENT", id, "OUT_OF_SCOPE", cancellation);
        return NotFound();
    }

    private IActionResult Complete(int status, string destination) =>
        status == 303 ? FormResults.SeeOther(Response, destination) : StatusCode(status);
}
