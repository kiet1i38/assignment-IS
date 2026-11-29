using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Core.Infrastructure;
using Microsoft.AspNetCore.Mvc.Filters;

namespace UniversityRecords.Web;

[AttributeUsage(AttributeTargets.Method)]
public sealed class FormFieldsAttribute(params string[] fields) : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        if (!request.HasFormContentType)
        {
            context.Result = new BadRequestResult();
            return;
        }

        var form = await request.ReadFormAsync(request.HttpContext.RequestAborted);
        if (form.Files.Count != 0 || form.Any(entry =>
                (entry.Key != "__RequestVerificationToken" && !fields.Contains(entry.Key, StringComparer.OrdinalIgnoreCase)) ||
                (entry.Value.Count > 1 && !string.Equals(entry.Key, "roles", StringComparison.OrdinalIgnoreCase))))
        {
            context.Result = new BadRequestResult();
            return;
        }

        await next();
    }
}

public sealed class ForbiddenAntiforgeryFilter : IAlwaysRunResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is IAntiforgeryValidationFailedResult)
            context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
    }

    public void OnResultExecuted(ResultExecutedContext context) { }
}

public static class FormResults
{
    public static IActionResult SeeOther(HttpResponse response, string location)
    {
        response.Headers.Location = location;
        return new StatusCodeResult(StatusCodes.Status303SeeOther);
    }
}
