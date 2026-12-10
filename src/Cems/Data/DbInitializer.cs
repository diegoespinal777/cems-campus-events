using Cems.Models;
using Cems.Security;
using Cems.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Cems.Data;

/// <summary>
/// Startup database preparation. Every step is controlled by configuration so production only does
/// what the operator enabled:
///   Database:MigrateOnStartup  -> apply pending EF Core migrations
///   Seed:Enabled               -> roles, Categories and the configured classroom accounts
///   Seed:SampleEvents          -> demo Events (only when the Events table is empty)
/// Passwords are never stored in source control; they come from user secrets (Development)
/// or the hosting environment variables (MonsterASP.NET).
/// </summary>
public static class DbInitializer
{
    private static readonly string[] DefaultCategories =
    {
        "Academic", "Career", "Social", "Sports", "Arts & Culture", "Technology"
    };

    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
    {
        var context = services.GetRequiredService<ApplicationDbContext>();

        if (configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            logger.LogInformation("Applying pending EF Core migrations.");
            await context.Database.MigrateAsync();
        }

        if (!configuration.GetValue<bool>("Seed:Enabled"))
        {
            return;
        }

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var clock = services.GetRequiredService<ApplicationClock>();

        foreach (var role in new[] { RoleNames.Organizer, RoleNames.Administrator })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        foreach (var name in DefaultCategories)
        {
            if (!await context.Categories.AnyAsync(category => category.Name == name))
            {
                context.Categories.Add(new Category { Name = name });
            }
        }

        await context.SaveChangesAsync();

        await EnsureAccountAsync(userManager, configuration, logger,
            "SeedAccounts:Administrator", "CEMS Administrator", RoleNames.Administrator);
        var organizer = await EnsureAccountAsync(userManager, configuration, logger,
            "SeedAccounts:Organizer", "Campus Events Office", RoleNames.Organizer);
        var secondOrganizer = await EnsureAccountAsync(userManager, configuration, logger,
            "SeedAccounts:SecondOrganizer", "Student Activities Council", RoleNames.Organizer);
        await EnsureAccountAsync(userManager, configuration, logger,
            "SeedAccounts:Participant", "Demo Participant", role: null);

        if (configuration.GetValue<bool>("Seed:SampleEvents") && organizer is not null &&
            !await context.Events.AnyAsync())
        {
            await SeedSampleEventsAsync(context, clock, organizer, secondOrganizer ?? organizer);
        }
    }

    private static async Task<ApplicationUser?> EnsureAccountAsync(UserManager<ApplicationUser> userManager,
        IConfiguration configuration, ILogger logger, string section, string displayName, string? role)
    {
        var email = configuration[$"{section}:Email"];
        var password = configuration[$"{section}:Password"];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogInformation("Seed account section {Section} is not configured; skipped.", section);
            return null;
        }

        var user = await userManager.FindByEmailAsync(email);

        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                DisplayName = configuration[$"{section}:DisplayName"] ?? displayName
            };

            var created = await userManager.CreateAsync(user, password);

            if (!created.Succeeded)
            {
                // Never log the password; only the Identity error codes.
                logger.LogWarning("Seed account {Section} could not be created: {Errors}", section,
                    string.Join(", ", created.Errors.Select(error => error.Code)));
                return null;
            }
        }

        if (role is not null && !await userManager.IsInRoleAsync(user, role))
        {
            await userManager.AddToRoleAsync(user, role);
        }

        return user;
    }

    private static async Task SeedSampleEventsAsync(ApplicationDbContext context, ApplicationClock clock,
        ApplicationUser organizer, ApplicationUser secondOrganizer)
    {
        var categories = await context.Categories.ToDictionaryAsync(category => category.Name, category => category.Id);
        var today = clock.Now.Date;

        Event Make(string title, string description, string category, string location, int daysAhead, int hour,
            int durationHours, int capacity, EventStatus status, ApplicationUser owner)
        {
            var start = today.AddDays(daysAhead).AddHours(hour);
            return new Event
            {
                Title = title,
                Description = description,
                CategoryId = categories.TryGetValue(category, out var categoryId) ? categoryId : categories.Values.First(),
                Location = location,
                StartDateTime = start,
                EndDateTime = start.AddHours(durationHours),
                Capacity = capacity,
                Status = status,
                CreatedAt = clock.Now,
                OrganizerId = owner.Id
            };
        }

        var events = new List<Event>
        {
            Make("Student Research Showcase", "Undergraduate research posters and short talks.", "Academic", "Library Hall A", 3, 10, 3, 60, EventStatus.Published, organizer),
            Make("Resume Review Clinic", "Bring your resume and get one-on-one feedback.", "Career", "Career Center 101", 4, 14, 2, 20, EventStatus.Published, organizer),
            Make("Welcome Back Mixer", "Music, snacks and new friends.", "Social", "Student Center Plaza", 5, 18, 3, 150, EventStatus.Published, secondOrganizer),
            Make("Intramural Volleyball Finals", "Cheer for the finalists.", "Sports", "Main Gym", 6, 17, 2, 200, EventStatus.Published, secondOrganizer),
            Make("Last Seat Workshop", "Tiny lab session with one seat (use it to demo capacity).", "Technology", "Engineering Lab 2", 7, 9, 2, 1, EventStatus.Published, organizer),
            Make("Intro to Git and GitHub", "Hands-on version control for beginners.", "Technology", "Computer Lab 3", 8, 13, 2, 30, EventStatus.Published, organizer),
            Make("Poetry Open Mic", "Share your work or just listen.", "Arts & Culture", "Theater Lobby", 9, 19, 2, 40, EventStatus.Published, secondOrganizer),
            Make("Graduate School Info Session", "Admissions, funding and timelines.", "Academic", "Auditorium B", 10, 11, 1, 80, EventStatus.Published, organizer),
            Make("Career Fair 2027", "Meet employers from across the island.", "Career", "Coliseum", 12, 9, 6, 500, EventStatus.Published, organizer),
            Make("Yoga on the Lawn", "All levels welcome; bring a mat.", "Sports", "North Lawn", 13, 7, 1, 35, EventStatus.Published, secondOrganizer),
            Make("Film Night: Classics", "Free popcorn and a classic film.", "Arts & Culture", "Auditorium A", 14, 19, 3, 120, EventStatus.Published, secondOrganizer),
            Make("Cybersecurity Talk", "Protecting your accounts and devices.", "Technology", "Engineering Hall 210", 15, 15, 2, 70, EventStatus.Published, organizer),
            Make("Study Skills Workshop", "Plan your semester and beat procrastination.", "Academic", "Library Room 4", 16, 10, 2, 25, EventStatus.Published, organizer),
            Make("Board Games Night", "Strategy, party and card games.", "Social", "Student Center 2F", 18, 18, 4, 50, EventStatus.Published, secondOrganizer),
            Make("Hackathon Kickoff", "Form teams and get the challenge brief.", "Technology", "Innovation Hub", 20, 9, 8, 100, EventStatus.Published, organizer),
            Make("Planning Committee (Draft)", "Draft Event owned by the first Organizer.", "Social", "Admin Building 3", 25, 10, 1, 15, EventStatus.Draft, organizer),
            Make("Spring Concert (Draft)", "Draft Event owned by the second Organizer; use it for the foreign-owner 404 demo.", "Arts & Culture", "Amphitheater", 30, 19, 3, 300, EventStatus.Draft, secondOrganizer)
        };

        context.Events.AddRange(events);
        await context.SaveChangesAsync();
    }
}
