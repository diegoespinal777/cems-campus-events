using Cems.Data;
using Cems.Models;
using Cems.Security;
using Cems.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Cems.Controllers;

/// <summary>UC-007 / FR-ADM-005..007, BR-CAT-001/002.</summary>
[Authorize(Roles = RoleNames.Administrator)]
public class AdminCategoriesController : Controller
{
    private const string DuplicateNameMessage = "A Category with this name already exists (names ignore letter case).";

    private readonly ApplicationDbContext _context;

    public AdminCategoriesController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var categories = await _context.Categories.AsNoTracking()
            .OrderBy(category => category.Name)
            .Select(category => new CategoryListItemViewModel
            {
                Id = category.Id,
                Name = category.Name,
                EventCount = category.Events.Count
            })
            .ToListAsync();

        return View(categories);
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View(new CategoryInputModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CategoryInputModel model)
    {
        var name = Normalize(model.Name);
        model.Name = name;
        ModelState.Remove(nameof(CategoryInputModel.Name));
        TryValidateModel(model);

        if (ModelState.IsValid && await NameExistsAsync(name, excludeId: null))
        {
            ModelState.AddModelError(nameof(CategoryInputModel.Name), DuplicateNameMessage);
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        _context.Categories.Add(new Category { Name = name });

        if (!await TrySaveAsync())
        {
            ModelState.AddModelError(nameof(CategoryInputModel.Name), DuplicateNameMessage);
            return View(model);
        }

        TempData["StatusMessage"] = $"Category \"{name}\" was created.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var category = await _context.Categories.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id);
        if (category is null)
        {
            return NotFound();
        }

        ViewData["CategoryId"] = id;
        return View(new CategoryInputModel { Name = category.Name });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, CategoryInputModel model)
    {
        var category = await _context.Categories.SingleOrDefaultAsync(item => item.Id == id);
        if (category is null)
        {
            return NotFound();
        }

        var name = Normalize(model.Name);
        model.Name = name;
        ModelState.Remove(nameof(CategoryInputModel.Name));
        TryValidateModel(model);

        // Exclude the current record so renaming "music" -> "Music" is allowed.
        if (ModelState.IsValid && await NameExistsAsync(name, excludeId: id))
        {
            ModelState.AddModelError(nameof(CategoryInputModel.Name), DuplicateNameMessage);
        }

        if (!ModelState.IsValid)
        {
            ViewData["CategoryId"] = id;
            return View(model);
        }

        category.Name = name;

        if (!await TrySaveAsync())
        {
            ViewData["CategoryId"] = id;
            ModelState.AddModelError(nameof(CategoryInputModel.Name), DuplicateNameMessage);
            return View(model);
        }

        TempData["StatusMessage"] = $"Category renamed to \"{name}\".";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var model = await _context.Categories.AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new CategoryDeleteViewModel
            {
                Id = item.Id,
                Name = item.Name,
                IsInUse = item.Events.Any()
            })
            .SingleOrDefaultAsync();

        return model is null ? NotFound() : View(model);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var category = await _context.Categories.SingleOrDefaultAsync(item => item.Id == id);
        if (category is null)
        {
            return NotFound();
        }

        if (await _context.Events.AnyAsync(eventItem => eventItem.CategoryId == id))
        {
            TempData["ErrorMessage"] = $"Category \"{category.Name}\" is in use by one or more Events and cannot be deleted.";
            return RedirectToAction(nameof(Index));
        }

        _context.Categories.Remove(category);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 547 })
        {
            // FK RESTRICT is the final guarantee if an Event was added concurrently.
            TempData["ErrorMessage"] = $"Category \"{category.Name}\" is in use and cannot be deleted.";
            return RedirectToAction(nameof(Index));
        }

        TempData["StatusMessage"] = $"Category \"{category.Name}\" was deleted.";
        return RedirectToAction(nameof(Index));
    }

    private static string Normalize(string? name)
    {
        return string.Join(' ', (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private Task<bool> NameExistsAsync(string name, int? excludeId)
    {
        // Name column uses a case-insensitive collation, so this comparison ignores case in SQL Server.
        return _context.Categories.AnyAsync(category =>
            category.Name == name && (!excludeId.HasValue || category.Id != excludeId.Value));
    }

    private async Task<bool> TrySaveAsync()
    {
        try
        {
            await _context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            _context.ChangeTracker.Clear();
            return false;
        }
    }
}
