using Cems.Data;
using Cems.Models;
using Cems.Security;
using Cems.Services;
using Cems.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Cems.Controllers;

/// <summary>
/// Public catalog (UC-001) and Organizer event management (UC-005, UC-006).
/// Role attributes live on the protected actions only, so anonymous browsing keeps working.
/// </summary>
public class EventsController : Controller
{
    private const int DefaultPageSize = 10;
    private static readonly int[] AllowedPageSizes = { 10, 25, 50 };

    private readonly ApplicationDbContext _context;
    private readonly ApplicationClock _clock;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ILogger<EventsController> _logger;

    public EventsController(ApplicationDbContext context, ApplicationClock clock,
        UserManager<ApplicationUser> userManager, ILogger<EventsController> logger)
    {
        _context = context;
        _clock = clock;
        _userManager = userManager;
        _logger = logger;
    }

    // =====================================================================================
    // UC-001 — Public catalog
    // =====================================================================================

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Index(string? search, int? categoryId, string? page, string? pageSize)
    {
        // An explicitly supplied invalid page size is a client error (HTTP 400).
        var currentPageSize = DefaultPageSize;
        if (Request.Query.ContainsKey(nameof(pageSize)))
        {
            if (!int.TryParse(pageSize, out currentPageSize) || !AllowedPageSizes.Contains(currentPageSize))
            {
                return InvalidPageSize(Url.Action(nameof(Index), "Events"));
            }
        }

        _logger.LogInformation("Loading Published upcoming CEMS events with public filters and paging.");
        var now = _clock.Now;

        // Eligibility predicate first (BR-EVT-005): Published and upcoming only.
        IQueryable<Event> query = _context.Events
            .AsNoTracking()
            .Where(eventItem => eventItem.Status == EventStatus.Published && eventItem.StartDateTime > now);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchTerm = search.Trim();
            query = query.Where(eventItem =>
                eventItem.Title.Contains(searchTerm) || eventItem.Location.Contains(searchTerm));
        }

        if (categoryId.HasValue)
        {
            query = query.Where(eventItem => eventItem.CategoryId == categoryId.Value);
        }

        // NFR-PER-002: COUNT and the page are both computed by SQL Server.
        var totalCount = await query.CountAsync();
        var totalPages = (int)Math.Ceiling(totalCount / (double)currentPageSize);
        var currentPage = NormalizePage(page, totalPages);
        var offset = (currentPage - 1) * currentPageSize;

        var events = await query
            .Include(eventItem => eventItem.Category)
            .OrderBy(eventItem => eventItem.StartDateTime)
            .ThenBy(eventItem => eventItem.Id)
            .Skip(offset)
            .Take(currentPageSize)
            .ToListAsync();

        var categories = await _context.Categories
            .AsNoTracking()
            .OrderBy(category => category.Name)
            .ToListAsync();

        return View(new EventSearchViewModel
        {
            Events = events,
            Categories = categories,
            Search = search,
            CategoryId = categoryId,
            CurrentPage = currentPage,
            PageSize = currentPageSize,
            PageSizeOptions = AllowedPageSizes,
            TotalCount = totalCount,
            TotalPages = totalPages
        });
    }

    /// <summary>FR-SRH-003/004/008: Published or Cancelled Events by direct link; Draft or missing -> 404.</summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Details(int id)
    {
        var eventItem = await _context.Events
            .AsNoTracking()
            .Include(item => item.Category)
            .Include(item => item.Organizer)
            .SingleOrDefaultAsync(item => item.Id == id &&
                (item.Status == EventStatus.Published || item.Status == EventStatus.Cancelled));

        if (eventItem is null)
        {
            return EventNotFound();
        }

        var registrationCount = await _context.Registrations.CountAsync(registration => registration.EventId == id);

        int? myRegistrationId = null;
        var userId = _userManager.GetUserId(User);
        if (userId is not null)
        {
            myRegistrationId = await _context.Registrations
                .Where(registration => registration.EventId == id && registration.UserId == userId)
                .Select(registration => (int?)registration.Id)
                .SingleOrDefaultAsync();
        }

        return View(new EventDetailsViewModel
        {
            EventItem = eventItem,
            CurrentRegistrationCount = registrationCount,
            RemainingCapacity = Math.Max(0, eventItem.Capacity - registrationCount),
            HasStarted = eventItem.StartDateTime <= _clock.Now,
            IsCurrentUserRegistered = myRegistrationId.HasValue,
            CurrentUserRegistrationId = myRegistrationId
        });
    }

    // =====================================================================================
    // UC-005 — Organizer management of OWNED events
    // =====================================================================================

    [HttpGet]
    [Authorize(Roles = RoleNames.Organizer)]
    public async Task<IActionResult> Manage()
    {
        var organizerId = _userManager.GetUserId(User)!;
        var now = _clock.Now;

        var rows = await _context.Events
            .AsNoTracking()
            .Where(eventItem => eventItem.OrganizerId == organizerId)
            .OrderBy(eventItem => eventItem.StartDateTime)
            .ThenBy(eventItem => eventItem.Id)
            .Select(eventItem => new ManageEventRow
            {
                Id = eventItem.Id,
                Title = eventItem.Title,
                CategoryName = eventItem.Category.Name,
                Location = eventItem.Location,
                StartDateTime = eventItem.StartDateTime,
                Status = eventItem.Status,
                Capacity = eventItem.Capacity,
                RegistrationCount = eventItem.Registrations.Count,
                HasStarted = eventItem.StartDateTime <= now
            })
            .ToListAsync();

        return View(new ManageEventsViewModel { Events = rows });
    }

    [HttpGet]
    [Authorize(Roles = RoleNames.Organizer)]
    public async Task<IActionResult> Create()
    {
        var start = _clock.Now.Date.AddDays(7).AddHours(10);
        var model = new EventInputModel
        {
            StartDateTime = start,
            EndDateTime = start.AddHours(2),
            Capacity = 30
        };
        await LoadCategoryOptionsAsync(model);
        return View(model);
    }

    /// <summary>FR-EVT-001/002/003/004: server assigns owner, Draft status and creation time.</summary>
    [HttpPost]
    [Authorize(Roles = RoleNames.Organizer)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(EventInputModel model)
    {
        await ValidateCategoryAsync(model);

        if (!ModelState.IsValid)
        {
            await LoadCategoryOptionsAsync(model);
            return View(model);
        }

        var eventItem = new Event
        {
            Title = model.Title.Trim(),
            Description = model.Description.Trim(),
            CategoryId = model.CategoryId!.Value,
            Location = model.Location.Trim(),
            StartDateTime = model.StartDateTime!.Value,
            EndDateTime = model.EndDateTime!.Value,
            Capacity = model.Capacity!.Value,
            Status = EventStatus.Draft,
            CreatedAt = _clock.Now,
            OrganizerId = _userManager.GetUserId(User)!
        };

        _context.Events.Add(eventItem);
        await _context.SaveChangesAsync();

        TempData["StatusMessage"] = $"\"{eventItem.Title}\" was saved as a Draft.";
        return RedirectToAction(nameof(Manage));
    }

    [HttpGet]
    [Authorize(Roles = RoleNames.Organizer)]
    public async Task<IActionResult> Edit(int id)
    {
        var organizerId = _userManager.GetUserId(User)!;

        // Owner predicate is part of the query: a foreign Event is indistinguishable from a missing one.
        var eventItem = await _context.Events.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id && item.OrganizerId == organizerId);

        if (eventItem is null)
        {
            return EventNotFound();
        }

        if (!IsEditable(eventItem))
        {
            TempData["ErrorMessage"] = EditRefusalMessage(eventItem);
            return RedirectToAction(nameof(Manage));
        }

        var model = new EventInputModel
        {
            Title = eventItem.Title,
            Description = eventItem.Description,
            CategoryId = eventItem.CategoryId,
            Location = eventItem.Location,
            StartDateTime = eventItem.StartDateTime,
            EndDateTime = eventItem.EndDateTime,
            Capacity = eventItem.Capacity
        };

        ViewData["EventId"] = eventItem.Id;
        ViewData["EventStatus"] = eventItem.Status;
        await LoadCategoryOptionsAsync(model);
        return View(model);
    }

    /// <summary>FR-EVT-006, BR-EVT-009, BR-EVT-010. Re-checks ownership and eligibility on the locked row.</summary>
    [HttpPost]
    [Authorize(Roles = RoleNames.Organizer)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, EventInputModel model)
    {
        var organizerId = _userManager.GetUserId(User)!;
        await ValidateCategoryAsync(model);

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var eventItem = await LoadOwnedEventForUpdateAsync(id, organizerId);

        if (eventItem is null)
        {
            await transaction.RollbackAsync();
            return EventNotFound();
        }

        if (!IsEditable(eventItem))
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = EditRefusalMessage(eventItem);
            return RedirectToAction(nameof(Manage));
        }

        if (eventItem.Status == EventStatus.Published)
        {
            var registrationCount = await _context.Registrations.CountAsync(registration => registration.EventId == id);

            if (model.Capacity.HasValue && model.Capacity.Value < registrationCount)
            {
                ModelState.AddModelError(nameof(EventInputModel.Capacity),
                    $"Capacity cannot be lower than the {registrationCount} current registration(s).");
            }

            if (model.StartDateTime.HasValue && model.StartDateTime.Value <= _clock.Now)
            {
                ModelState.AddModelError(nameof(EventInputModel.StartDateTime),
                    "A Published Event must keep a start date and time in the future.");
            }
        }

        if (!ModelState.IsValid)
        {
            await transaction.RollbackAsync();
            ViewData["EventId"] = id;
            ViewData["EventStatus"] = eventItem.Status;
            await LoadCategoryOptionsAsync(model);
            return View(model);
        }

        eventItem.Title = model.Title.Trim();
        eventItem.Description = model.Description.Trim();
        eventItem.CategoryId = model.CategoryId!.Value;
        eventItem.Location = model.Location.Trim();
        eventItem.StartDateTime = model.StartDateTime!.Value;
        eventItem.EndDateTime = model.EndDateTime!.Value;
        eventItem.Capacity = model.Capacity!.Value;

        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["StatusMessage"] = $"\"{eventItem.Title}\" was updated.";
        return RedirectToAction(nameof(Manage));
    }

    /// <summary>FR-EVT-007, BR-EVT-002: only an owned future Draft can be published.</summary>
    [HttpPost]
    [Authorize(Roles = RoleNames.Organizer)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(int id)
    {
        var organizerId = _userManager.GetUserId(User)!;

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var eventItem = await LoadOwnedEventForUpdateAsync(id, organizerId);

        if (eventItem is null)
        {
            await transaction.RollbackAsync();
            return EventNotFound();
        }

        if (eventItem.Status != EventStatus.Draft)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Only a Draft Event can be published.";
            return RedirectToAction(nameof(Manage));
        }

        if (eventItem.StartDateTime <= _clock.Now)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "A Draft Event can be published only before its start date and time.";
            return RedirectToAction(nameof(Manage));
        }

        eventItem.Status = EventStatus.Published;
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["StatusMessage"] = $"\"{eventItem.Title}\" was published.";
        return RedirectToAction(nameof(Manage));
    }

    /// <summary>FR-EVT-009/010, BR-EVT-006/007: cancel an owned Published Event before it starts; row is kept.</summary>
    [HttpPost]
    [Authorize(Roles = RoleNames.Organizer)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        var organizerId = _userManager.GetUserId(User)!;

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var eventItem = await LoadOwnedEventForUpdateAsync(id, organizerId);

        if (eventItem is null)
        {
            await transaction.RollbackAsync();
            return EventNotFound();
        }

        if (eventItem.Status != EventStatus.Published)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Only a Published Event can be cancelled.";
            return RedirectToAction(nameof(Manage));
        }

        if (eventItem.StartDateTime <= _clock.Now)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "A Published Event can be cancelled only before it starts.";
            return RedirectToAction(nameof(Manage));
        }

        eventItem.Status = EventStatus.Cancelled;
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["StatusMessage"] = $"\"{eventItem.Title}\" was cancelled.";
        return RedirectToAction(nameof(Manage));
    }

    /// <summary>Read-only confirmation page (GET never deletes).</summary>
    [HttpGet]
    [Authorize(Roles = RoleNames.Organizer)]
    public async Task<IActionResult> Delete(int id)
    {
        var organizerId = _userManager.GetUserId(User)!;

        var eventItem = await _context.Events.AsNoTracking()
            .Include(item => item.Category)
            .SingleOrDefaultAsync(item => item.Id == id && item.OrganizerId == organizerId);

        if (eventItem is null)
        {
            return EventNotFound();
        }

        if (eventItem.Status != EventStatus.Draft)
        {
            TempData["ErrorMessage"] = "Only a Draft Event can be deleted. Published Events are cancelled instead.";
            return RedirectToAction(nameof(Manage));
        }

        return View(eventItem);
    }

    /// <summary>FR-EVT-011, BR-EVT-008: permanently delete an owned Draft with no registrations.</summary>
    [HttpPost, ActionName("Delete")]
    [Authorize(Roles = RoleNames.Organizer)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var organizerId = _userManager.GetUserId(User)!;

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var eventItem = await LoadOwnedEventForUpdateAsync(id, organizerId);

        if (eventItem is null)
        {
            await transaction.RollbackAsync();
            return EventNotFound();
        }

        if (eventItem.Status != EventStatus.Draft)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Only a Draft Event can be deleted.";
            return RedirectToAction(nameof(Manage));
        }

        if (await _context.Registrations.AnyAsync(registration => registration.EventId == id))
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "This Draft has registrations and cannot be deleted.";
            return RedirectToAction(nameof(Manage));
        }

        _context.Events.Remove(eventItem);
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["StatusMessage"] = $"\"{eventItem.Title}\" was permanently deleted.";
        return RedirectToAction(nameof(Manage));
    }

    // =====================================================================================
    // UC-006 — Registrations for an owned Event (dual-role Organizer+Administrator may read any)
    // =====================================================================================

    [HttpGet]
    [Authorize(Roles = RoleNames.Organizer)]
    public async Task<IActionResult> Registrations(int id)
    {
        var organizerId = _userManager.GetUserId(User)!;
        var isAdministrator = User.IsInRole(RoleNames.Administrator);

        var eventItem = await _context.Events.AsNoTracking()
            .Where(item => item.Id == id && (item.OrganizerId == organizerId || isAdministrator))
            .Select(item => new { item.Id, item.Title, item.Status, item.StartDateTime, item.Capacity, item.OrganizerId })
            .SingleOrDefaultAsync();

        if (eventItem is null)
        {
            return EventNotFound();
        }

        var participants = await _context.Registrations.AsNoTracking()
            .Where(registration => registration.EventId == eventItem.Id)
            .OrderBy(registration => registration.CreatedAt)
            .ThenBy(registration => registration.Id)
            .Select(registration => new OrganizerRegistrationParticipantViewModel
            {
                DisplayName = registration.User.DisplayName,
                Email = registration.User.Email ?? string.Empty,
                RegisteredAt = registration.CreatedAt
            })
            .ToListAsync();

        return View(new OrganizerRegistrationViewModel
        {
            EventId = eventItem.Id,
            EventTitle = eventItem.Title,
            Status = eventItem.Status,
            StartDateTime = eventItem.StartDateTime,
            Capacity = eventItem.Capacity,
            CurrentRegistrationCount = participants.Count,
            RemainingCapacity = Math.Max(0, eventItem.Capacity - participants.Count),
            IsOwner = eventItem.OrganizerId == organizerId,
            Participants = participants
        });
    }

    // =====================================================================================
    // Helpers
    // =====================================================================================

    private async Task<Event?> LoadOwnedEventForUpdateAsync(int id, string organizerId)
    {
        var eventItem = await EventWriteLock.LoadAsync(_context, id);
        return eventItem?.OrganizerId == organizerId ? eventItem : null;
    }

    private bool IsEditable(Event eventItem)
    {
        return eventItem.Status == EventStatus.Draft ||
            (eventItem.Status == EventStatus.Published && eventItem.StartDateTime > _clock.Now);
    }

    private static string EditRefusalMessage(Event eventItem)
    {
        return eventItem.Status == EventStatus.Cancelled
            ? "A Cancelled Event can no longer be edited."
            : "A Published Event can no longer be edited after it starts.";
    }

    private async Task ValidateCategoryAsync(EventInputModel model)
    {
        // BR-EVT-004: a tampered CategoryId that does not exist is rejected before saving.
        if (model.CategoryId.HasValue &&
            !await _context.Categories.AnyAsync(category => category.Id == model.CategoryId.Value))
        {
            ModelState.AddModelError(nameof(EventInputModel.CategoryId), "Select an existing Category.");
        }
    }

    private async Task LoadCategoryOptionsAsync(EventInputModel model)
    {
        model.CategoryOptions = await _context.Categories.AsNoTracking()
            .OrderBy(category => category.Name)
            .Select(category => new SelectListItem
            {
                Value = category.Id.ToString(),
                Text = category.Name,
                Selected = model.CategoryId == category.Id
            })
            .ToListAsync();
    }

    private static int NormalizePage(string? rawPage, int totalPages)
    {
        // Missing / malformed / zero / negative -> 1; beyond the last page -> last page.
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

    private ViewResult InvalidPageSize(string? returnUrl)
    {
        Response.StatusCode = StatusCodes.Status400BadRequest;
        return View("BadRequest", new ErrorPageViewModel
        {
            Title = "Invalid Page Size",
            Message = "Choose a page size of 10, 25, or 50.",
            ReturnUrl = returnUrl,
            ReturnLabel = "Return to Events"
        });
    }

    private ViewResult EventNotFound()
    {
        Response.StatusCode = StatusCodes.Status404NotFound;
        return View("EventNotFound");
    }
}
