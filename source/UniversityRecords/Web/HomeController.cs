using Microsoft.AspNetCore.Mvc;

namespace UniversityRecords.Web;

public sealed class HomeController : Controller
{
    [HttpGet("/")]
    public IActionResult Index() => View();
}
