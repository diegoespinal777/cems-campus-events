using System.Net;
using Cems.Models;

namespace Cems.Tests;

/// <summary>UC-001 public catalog through real HTTP requests (FR-SRH-001..009).</summary>
public class EventsHttpTests
{
    [Fact]
    public async Task Catalog_ShowsOnlyPublishedUpcomingEvents_InChronologicalOrder()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using (var context = database.CreateContext())
        {
            var organizer = await TestData.AddUserAsync(context, "organizer", "Organizer");
            var category = await TestData.AddCategoryAsync(context);
            await TestData.AddEventAsync(context, organizer.Id, category.Id, "Later Published", EventStatus.Published, 9);
            await TestData.AddEventAsync(context, organizer.Id, category.Id, "Sooner Published", EventStatus.Published, 2);
            await TestData.AddEventAsync(context, organizer.Id, category.Id, "Hidden Draft", EventStatus.Draft, 3);
            await TestData.AddEventAsync(context, organizer.Id, category.Id, "Hidden Cancelled", EventStatus.Cancelled, 3);
            await TestData.AddEventAsync(context, organizer.Id, category.Id, "Hidden Past", EventStatus.Published, -2);
        }

        await using var host = TestHost.Create(database, TestData.FixedClock());
        var client = TestHost.CreateClient(host);

        var html = await client.GetStringAsync("/Events");

        Assert.Contains("Sooner Published", html);
        Assert.Contains("Later Published", html);
        Assert.DoesNotContain("Hidden Draft", html);
        Assert.DoesNotContain("Hidden Cancelled", html);
        Assert.DoesNotContain("Hidden Past", html);
        Assert.True(html.IndexOf("Sooner Published", StringComparison.Ordinal) <
                    html.IndexOf("Later Published", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Catalog_SearchAndPaging_RetainCriteriaAndNormalizePage()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using (var context = database.CreateContext())
        {
            var organizer = await TestData.AddUserAsync(context, "organizer", "Organizer");
            var category = await TestData.AddCategoryAsync(context);
            for (var day = 1; day <= 12; day++)
            {
                await TestData.AddEventAsync(context, organizer.Id, category.Id, $"Robotics Session {day:00}", EventStatus.Published, day);
            }
            await TestData.AddEventAsync(context, organizer.Id, category.Id, "Poetry Night", EventStatus.Published, 4);
        }

        await using var host = TestHost.Create(database, TestData.FixedClock());
        var client = TestHost.CreateClient(host);

        var firstPage = await client.GetStringAsync("/Events?search=Robotics");
        Assert.Contains("of <strong>12</strong>", firstPage);
        Assert.Contains("Robotics Session 01", firstPage);
        Assert.DoesNotContain("Robotics Session 11", firstPage);
        Assert.DoesNotContain("Poetry Night", firstPage);
        Assert.Contains("search=Robotics", firstPage);

        // Beyond the last page -> last page; malformed page -> first page.
        var beyond = await client.GetStringAsync("/Events?search=Robotics&page=99");
        Assert.Contains("Robotics Session 12", beyond);
        var malformed = await client.GetStringAsync("/Events?search=Robotics&page=abc");
        Assert.Contains("Robotics Session 01", malformed);
    }

    [Fact]
    public async Task Catalog_NoMatches_ShowsClearMessage()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var host = TestHost.Create(database, TestData.FixedClock());
        var client = TestHost.CreateClient(host);

        var html = await client.GetStringAsync("/Events?search=nothing-matches-this");

        Assert.Contains("No upcoming events match your search", html);
        Assert.DoesNotContain("aria-label=\"Event results pages\"", html);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("7")]
    [InlineData("abc")]
    public async Task Catalog_InvalidPageSize_Returns400(string pageSize)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var host = TestHost.Create(database, TestData.FixedClock());
        var client = TestHost.CreateClient(host);

        var response = await client.GetAsync($"/Events?pageSize={pageSize}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Details_DraftIs404_CancelledIsVisibleAndMarked()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        int draftId, cancelledId;
        await using (var context = database.CreateContext())
        {
            var organizer = await TestData.AddUserAsync(context, "organizer", "Organizer");
            var category = await TestData.AddCategoryAsync(context);
            draftId = (await TestData.AddEventAsync(context, organizer.Id, category.Id, "Secret Draft", EventStatus.Draft)).Id;
            cancelledId = (await TestData.AddEventAsync(context, organizer.Id, category.Id, "Called Off", EventStatus.Cancelled)).Id;
        }

        await using var host = TestHost.Create(database, TestData.FixedClock());
        var client = TestHost.CreateClient(host);

        var draft = await client.GetAsync($"/Events/Details/{draftId}");
        Assert.Equal(HttpStatusCode.NotFound, draft.StatusCode);
        Assert.DoesNotContain("Secret Draft", await draft.Content.ReadAsStringAsync());

        var cancelled = await client.GetAsync($"/Events/Details/{cancelledId}");
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        var html = await cancelled.Content.ReadAsStringAsync();
        Assert.Contains("Cancelled.", html);
        Assert.DoesNotContain("Register for this event", html);

        var missing = await client.GetAsync("/Events/Details/999999");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }
}
