using System.Diagnostics;
using Cems.Models;
using Cems.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cems.Controllers;

public class HomeController : Controller
{
    private readonly IConfiguration _configuration;

    public HomeController(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public IActionResult Index()
    {
        return RedirectToAction("Index", "Events");
    }

    public IActionResult Privacy()
    {
        return View();
    }

    /// <summary>Target of UseExceptionHandler: generic message + correlation id only.</summary>
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        Response.StatusCode = StatusCodes.Status500InternalServerError;
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }

    /// <summary>Friendly page for bare status codes such as an unknown URL (404).</summary>
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [Route("Home/Status/{code:int}")]
    public IActionResult Status(int code)
    {
        Response.StatusCode = code;
        ViewData["StatusCode"] = code;
        return View("StatusCode");
    }

    /// <summary>
    /// Bonus scenario 2 (safe unexpected-error response). Disabled unless
    /// Diagnostics:EnableFaultEndpoint is true, and only an Administrator can trigger it.
    /// </summary>
    [HttpPost]
    [Authorize(Roles = RoleNames.Administrator)]
    public IActionResult TriggerFault()
    {
        if (!_configuration.GetValue<bool>("Diagnostics:EnableFaultEndpoint"))
        {
            return NotFound();
        }

        throw new InvalidOperationException("Simulated CEMS fault for the safe-error demonstration.");
    }
}
