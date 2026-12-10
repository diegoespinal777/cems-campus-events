using Cems.Data;
using Cems.Models;
using Cems.Security;
using Cems.Services;
using Cems.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Cems.Controllers;

/// <summary>UC-008 — application-wide Event oversight (FR-ADM-001, FR-ADM-003, FR-ADM-004).</summary>
[Authorize(Roles = RoleNames.Administrator)]
public class AdminController : Controller
{
    private const int DefaultPageSize = 10;
    private static readonly int[] AllowedPageSizes = { 10, 25, 50 };

    private readonly ApplicationDbContext _context;
    private readonly ApplicationClock _clock;

    public AdminController(ApplicationDbContext context, ApplicationClock clock)
    {
        _context = context;
        _clock = clock;
    }

    [HttpGet]
    public IActionResult Index()
    {
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> Events(string? page, string? pageSize)
    {
        var currentPageSize = DefaultPageSize;
        if (Request.Query.ContainsKey(nameof(pageSize)))
        {
            if (!int.TryParse(pageSize, out currentPageSize) || !AllowedPageSizes.Contains(currentPageSize))
            {
                Response.StatusCode = StatusCodes.Status400BadRequest;
                return View("BadRequest", new ErrorPageViewModel
                {
                    Title = "Invalid Page Size",
                    Message = "Choose a page size of 10, 25, or 50.",
                    ReturnUrl = Url.Action(nameof(Events)),
                    ReturnLabel = "Return to Event oversight"
                });
            }
        }

        var now = _clock.Now;

        // ALL organizers and ALL statuses — no public eligibility filter here.
        var query = _context.Events.AsNoTracking();
        var totalCount = await query.CountAsync();
        var totalPages = (int)Math.Ceiling(totalCount / (double)currentPageSize);
        var currentPage = NormalizePage(page, totalPages);

        var rows = await query
            .OrderBy(eventItem => eventItem.StartDateTime)
            .ThenBy(eventItem => eventItem.Id)
            .Skip((currentPage - 1) * currentPageSize)
            .Take(currentPageSize)
            .Select(eventItem => new AdminEventRow
            {
                Id = eventItem.Id,
                Title = eventItem.Title,
                OrganizerName = eventItem.Organizer.DisplayName,
                CategoryName = eventItem.Category.Name,
                StartDateTime = eventItem.StartDateTime,
                Status = eventItem.Status,
                Capacity = eventItem.Capacity,
                RegistrationCount = eventItem.Registrations.Count,
                HasStarted = eventItem.StartDateTime <= now
            })
            .ToListAsync();

        return View(new AdminEventsViewModel
        {
            Events = rows,
            TotalCount = totalCount,
            CurrentPage = currentPage,
            PageSize = currentPageSize,
            TotalPages = totalPages,
            PageSizeOptions = AllowedPageSizes
        });
    }

    /// <summary>Cancel ANY eligible Published Event that has not started (BR-EVT-006).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelEvent(int id, int? page, int? pageSize)
    {
        var size = pageSize.HasValue && AllowedPageSizes.Contains(pageSize.Value) ? pageSize.Value : DefaultPageSize;
        var returnRoute = new { page = Math.Max(1, page ?? 1), pageSize = size };

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var eventItem = await EventWriteLock.LoadAsync(_context, id);

        if (eventItem is null)
        {
            await transaction.RollbackAsync();
            return NotFound();
        }

        if (eventItem.Status != EventStatus.Published)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Only a Published Event can be cancelled.";
            return RedirectToAction(nameof(Events), returnRoute);
        }

        if (eventItem.StartDateTime <= _clock.Now)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "A Published Event can be cancelled only before it starts.";
            return RedirectToAction(nameof(Events), returnRoute);
        }

        eventItem.Status = EventStatus.Cancelled;
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["StatusMessage"] = $"\"{eventItem.Title}\" was cancelled by an Administrator.";
        return RedirectToAction(nameof(Events), returnRoute);
    }

    private static int NormalizePage(string? rawPage, int totalPages)
    {
        if (!int.TryParse(rawPage, out var page) || page < 1)
        {
            page = 1;
        }

        if (totalPages > 0 && page > totalPages)
        {
            page = totalPages;
        }

        return totalPages == 0 ? 1 : page;
    }
}
