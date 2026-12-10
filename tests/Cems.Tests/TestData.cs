using Cems.Data;
using Cems.Models;
using Microsoft.Extensions.Time.Testing;

namespace Cems.Tests;

/// <summary>Shared fixed clock and small builders for relational test data.</summary>
public static class TestData
{
    /// <summary>2026-04-15 12:00 in the application zone (UTC-04:00).</summary>
    public static readonly DateTime LocalNow = new(2026, 4, 15, 12, 0, 0);

    public static FakeTimeProvider FixedClock()
    {
        return new FakeTimeProvider(new DateTimeOffset(2026, 4, 15, 16, 0, 0, TimeSpan.Zero));
    }

    public static async Task<ApplicationUser> AddUserAsync(ApplicationDbContext context, string id, string displayName)
    {
        var user = new ApplicationUser
        {
            Id = id,
            UserName = $"{id}@example.test",
            NormalizedUserName = $"{id}@EXAMPLE.TEST".ToUpperInvariant(),
            Email = $"{id}@example.test",
            NormalizedEmail = $"{id}@EXAMPLE.TEST".ToUpperInvariant(),
            DisplayName = displayName,
            SecurityStamp = Guid.NewGuid().ToString()
        };
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user;
    }

    public static async Task<Category> AddCategoryAsync(ApplicationDbContext context, string name = "Academic")
    {
        var category = new Category { Name = name };
        context.Categories.Add(category);
        await context.SaveChangesAsync();
        return category;
    }

    public static async Task<Event> AddEventAsync(ApplicationDbContext context, string organizerId, int categoryId,
        string title, EventStatus status, int daysFromNow = 5, int capacity = 10, string location = "Main Hall")
    {
        var start = LocalNow.AddDays(daysFromNow);
        var eventItem = new Event
        {
            Title = title,
            Description = "Test event",
            Location = location,
            StartDateTime = start,
            EndDateTime = start.AddHours(2),
            Capacity = capacity,
            Status = status,
            CreatedAt = LocalNow,
            CategoryId = categoryId,
            OrganizerId = organizerId
        };
        context.Events.Add(eventItem);
        await context.SaveChangesAsync();
        return eventItem;
    }
}
