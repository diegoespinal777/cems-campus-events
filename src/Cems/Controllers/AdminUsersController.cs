using Cems.Models;
using Cems.Security;
using Cems.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Cems.Controllers;

/// <summary>UC-007 / FR-ADM-002 — grant or remove Organizer membership for existing users.</summary>
[Authorize(Roles = RoleNames.Administrator)]
public class AdminUsersController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;

    public AdminUsersController(UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager)
    {
        _userManager = userManager;
        _roleManager = roleManager;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var organizerIds = (await _userManager.GetUsersInRoleAsync(RoleNames.Organizer))
            .Select(user => user.Id).ToHashSet();
        var administratorIds = (await _userManager.GetUsersInRoleAsync(RoleNames.Administrator))
            .Select(user => user.Id).ToHashSet();

        var users = await _userManager.Users.AsNoTracking()
            .OrderBy(user => user.Email)
            .Select(user => new AdminUserViewModel
            {
                Id = user.Id,
                DisplayName = user.DisplayName,
                Email = user.Email ?? string.Empty
            })
            .ToListAsync();

        foreach (var user in users)
        {
            user.IsOrganizer = organizerIds.Contains(user.Id);
            user.IsAdministrator = administratorIds.Contains(user.Id);
        }

        return View(users);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GrantOrganizer(string id)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
        {
            return NotFound();
        }

        await EnsureOrganizerRoleExistsAsync();

        if (await _userManager.IsInRoleAsync(user, RoleNames.Organizer))
        {
            TempData["StatusMessage"] = $"{user.DisplayName} is already an Organizer.";
            return RedirectToAction(nameof(Index));
        }

        var result = await _userManager.AddToRoleAsync(user, RoleNames.Organizer);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = "Organizer access could not be granted.";
            return RedirectToAction(nameof(Index));
        }

        // Invalidate existing cookies so the new role is picked up at the next sign-in.
        await _userManager.UpdateSecurityStampAsync(user);
        TempData["StatusMessage"] = $"Organizer access granted to {user.DisplayName}. They must sign in again.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveOrganizer(string id)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
        {
            return NotFound();
        }

        if (!await _userManager.IsInRoleAsync(user, RoleNames.Organizer))
        {
            TempData["StatusMessage"] = $"{user.DisplayName} is not an Organizer.";
            return RedirectToAction(nameof(Index));
        }

        var result = await _userManager.RemoveFromRoleAsync(user, RoleNames.Organizer);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = "Organizer access could not be removed.";
            return RedirectToAction(nameof(Index));
        }

        // Existing Events keep their owner; only future management access is removed.
        await _userManager.UpdateSecurityStampAsync(user);
        TempData["StatusMessage"] = $"Organizer access removed from {user.DisplayName}.";
        return RedirectToAction(nameof(Index));
    }

    private async Task EnsureOrganizerRoleExistsAsync()
    {
        if (!await _roleManager.RoleExistsAsync(RoleNames.Organizer))
        {
            await _roleManager.CreateAsync(new IdentityRole(RoleNames.Organizer));
        }
    }
}
