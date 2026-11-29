using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniversityRecords.Audit;
using UniversityRecords.Data;
using UniversityRecords.Identity;
using UniversityRecords.Web;

namespace UniversityRecords.Academic;

public sealed class GradeForm
{
    [Required, StringLength(16)] public string Score { get; init; } = "";
    [Range(0, long.MaxValue)] public long? Version { get; init; }
}

[Authorize]
public sealed class GradeController(GradeService grades, AcademicReader records, AuditWriter audit) : Controller
{
    private SessionActor Actor => SessionIdentity.Actor(HttpContext)!;

    [HttpGet("/courses/{id:guid}/roster"), Authorize(Roles = RoleCodes.Lecturer + "," + RoleCodes.Registrar), RecordRead("COURSE")]
    public async Task<IActionResult> Roster(Guid id, CancellationToken cancellation)
    {
        var course = await records.RosterAsync(Actor, id, cancellation);
        if (course is not null)
            return View(course);
        await audit.AppendOnceAsync(AuditWriter.RequestId(HttpContext), AuditKind.RECORD_ACCESS_REJECTED,
            Actor.UserId, Actor.Role, "COURSE", id, "OUT_OF_SCOPE", cancellation);
        return NotFound();
    }

    [HttpPost("/enrollments/{id:guid}/grade/create"), FormFields("score"), GradeMutation]
    public Task<IActionResult> Create(Guid id, [FromForm] GradeForm form, CancellationToken cancellation) =>
        Save(id, form, create: true, cancellation);

    [HttpPost("/enrollments/{id:guid}/grade/update"), FormFields("score", "version"), GradeMutation]
    public Task<IActionResult> Update(Guid id, [FromForm] GradeForm form, CancellationToken cancellation) =>
        Save(id, form, create: false, cancellation);

    private async Task<IActionResult> Save(Guid id, GradeForm form, bool create, CancellationToken cancellation)
    {
        if (Actor.Role != RoleCodes.Lecturer)
            return StatusCode(403);
        if (!ModelState.IsValid || (!create && form.Version is null) || !GradeService.TryScore(form.Score, out var score))
            return BadRequest();

        var outcome = await grades.SaveAsync(Actor, id, score, create, form.Version,
            AuditWriter.RequestId(HttpContext), cancellation);
        HttpContext.Items[typeof(GradeOutcome)] = outcome;
        return outcome.Status == 303 ? FormResults.SeeOther(Response, "/courses") : StatusCode(outcome.Status);
    }
}
