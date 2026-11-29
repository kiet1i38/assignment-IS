using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using UniversityRecords.Academic;
using UniversityRecords.Identity;

namespace UniversityRecords.Audit;

[AttributeUsage(AttributeTargets.Method)]
public sealed class GradeMutationAttribute : Attribute, IAsyncAlwaysRunResultFilter, IOrderedFilter
{
    public int Order => 100;

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is IStatusCodeActionResult { StatusCode: >= 400 and < 500 } denied)
            await RecordDenialAsync(context.HttpContext, denied.StatusCode!.Value);
        await next();
    }

    internal static async Task RecordDenialAsync(HttpContext request, int status)
    {
        var actor = SessionIdentity.Actor(request);
        var audit = request.RequestServices.GetRequiredService<AuditWriter>();
        Guid? target = Guid.TryParse(request.Request.RouteValues["id"]?.ToString(), out var id) ? id : null;
        var outcome = request.Items[typeof(GradeOutcome)] as GradeOutcome;
        var reason = outcome?.Detail ?? status switch
        {
            401 => "AUTHENTICATION_REQUIRED",
            403 => "ACCESS_DENIED",
            _ => "INVALID_INPUT"
        };
        var requestId = AuditWriter.RequestId(request);
        await audit.AppendOnceAsync(requestId, AuditKind.GRADE_WRITE_REJECTED, actor?.UserId, actor?.Role,
            "ENROLLMENT", target, reason, request.RequestAborted);
        if (outcome?.RecordOutsideScope == true)
            await audit.AppendOnceAsync(requestId, AuditKind.RECORD_ACCESS_REJECTED, actor?.UserId, actor?.Role,
                "ENROLLMENT", target, "OUT_OF_SCOPE", request.RequestAborted);
    }
}
