using UniversityRecords.Identity;

namespace UniversityRecords.Audit;

[AttributeUsage(AttributeTargets.Method)]
public sealed class RecordReadAttribute(string targetType) : Attribute
{
    public async Task RecordDenialAsync(HttpContext request)
    {
        var actor = SessionIdentity.Actor(request);
        var audit = request.RequestServices.GetRequiredService<AuditWriter>();
        Guid? target = Guid.TryParse(request.Request.RouteValues["id"]?.ToString(), out var id) ? id : null;
        await audit.AppendOnceAsync(AuditWriter.RequestId(request), AuditKind.RECORD_ACCESS_REJECTED,
            actor?.UserId, actor?.Role, targetType, target, "ROLE_DENIED", request.RequestAborted);
    }
}
