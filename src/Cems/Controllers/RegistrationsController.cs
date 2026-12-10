using Cems.Data;
using Cems.Models;
using Cems.Services;
using Cems.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Cems.Controllers;

/// <summary>UC-003 and UC-004. Every action requires an authenticated user (BR-AUT-001, FR-ACC-006).</summary>
[Authorize]
public class RegistrationsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly RegistrationService _registrationService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationClock _clock;

    public RegistrationsController(ApplicationDbContext context, RegistrationService registrationService,
        UserManager<ApplicationUser> userManager, ApplicationClock clock)
    {
        _context = context;
        _registrationService = registrationService;
        _userManager = userManager;
        _clock = clock;
    }

    /// <summary>UC-003: POST /Registrations/Register  (form field eventId).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(int eventId)
    {
        // The participant identity comes from the authentication cookie, never from the form.
        var userId = _userManager.GetUserId(User);
        if (userId is null)
        {
            return Challenge();
        }

        var result = await _registrationService.TryRegisterAsync(userId, eventId);

        switch (result)
        {
            case RegistrationAttemptStatus.EventNotFound:
                Response.StatusCode = StatusCodes.Status404NotFound;
                return View("~/Views/Events/EventNotFound.cshtml");
            case RegistrationAttemptStatus.Success:
                TempData["StatusMessage"] = "You are registered for this Event.";
                break;
            case RegistrationAttemptStatus.Duplicate:
                TempData["ErrorMessage"] = "You already have a current registration for this Event.";
                break;
            case RegistrationAttemptStatus.Full:
                TempData["ErrorMessage"] = "No places are available for this Event.";
                break;
            default:
                TempData["ErrorMessage"] =
                    "Registration is unavailable: the Event is not open (it may be a Draft, cancelled, or already started).";
                break;
        }

        return RedirectToAction("Details", "Events", new { id = eventId });
    }

    /// <summary>UC-004: list of the signed-in participant's current registrations.</summary>
    [HttpGet]
    public async Task<IActionResult> Mine()
    {
        var userId = _userManager.GetUserId(User)!;
        var now = _clock.Now;

        var registrations = await _context.Registrations.AsNoTracking()
            .Where(registration => registration.UserId == userId)
            .OrderBy(registration => registration.Event.StartDateTime)
            .ThenBy(registration => registration.Id)
            .Select(registration => new MyRegistrationViewModel
            {
                RegistrationId = registration.Id,
                EventId = registration.EventId,
                EventTitle = registration.Event.Title,
                Location = registration.Event.Location,
                StartDateTime = registration.Event.StartDateTime,
                Status = registration.Event.Status,
                RegisteredAt = registration.CreatedAt,
                CanCancel = registration.Event.StartDateTime > now
            })
            .ToListAsync();

        return View(registrations);
    }

    /// <summary>UC-004: cancel own registration before the Event begins; releases the place.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? returnTo = null)
    {
        var userId = _userManager.GetUserId(User);
        if (userId is null)
        {
            return Challenge();
        }

        var result = await _registrationService.CancelAsync(userId, id);

        switch (result)
        {
            case RegistrationCancelStatus.NotFound:
                // Someone else's registration and a missing one look the same (BR-REG-005).
                return NotFound();
            case RegistrationCancelStatus.EventStarted:
                TempData["ErrorMessage"] = "A Registration can be cancelled only before the Event begins.";
                break;
            default:
                TempData["StatusMessage"] = "Your Registration was cancelled and the place is available again.";
                break;
        }

        if (!string.IsNullOrEmpty(returnTo) && Url.IsLocalUrl(returnTo))
        {
            return LocalRedirect(returnTo);
        }

        return RedirectToAction(nameof(Mine));
    }
}
