using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace UniversityRecords.Web;

public sealed class HomeController : Controller
{
    [HttpGet("/"), AllowAnonymous]
    public IActionResult Index() => View();
}
