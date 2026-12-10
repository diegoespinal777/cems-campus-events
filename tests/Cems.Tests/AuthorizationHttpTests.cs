using System.Net;
using Cems.Models;
using Cems.Security;
using Microsoft.EntityFrameworkCore;

namespace Cems.Tests;

/// <summary>Authentication, role and ownership boundaries through real HTTP (BR-AUT-001..004, AC-010).</summary>
public class AuthorizationHttpTests
{
    [Fact]
    public async Task Anonymous_ProtectedPage_RedirectsToLoginWithReturnUrl()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var host = TestHost.Create(database, TestData.FixedClock());
        var client = TestHost.CreateClient(host);

        var response = await client.GetAsync("/Registrations/Mine");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.ToString();
        Assert.Contains("/Account/Login", location);
        Assert.Contains("ReturnUrl=%2FRegistrations%2FMine", location);
    }

    [Fact]
    public async Task Register_Login_Logout_Flow_Works()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var host = TestHost.Create(database, TestData.FixedClock());
        var client = TestHost.CreateClient(host);

        var created = await TestHost.PostFormAsync(client, "/Account/Register", "/Account/Register", new Dictionary<string, string>
        {
            ["DisplayName"] = "New Student",
            ["Email"] = "new.student@example.test",
            ["Password"] = TestHost.Password,
            ["ConfirmPassword"] = TestHost.Password
        });
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);

        // Same login identity again -> rejected (FR-ACC-002).
        var duplicate = await TestHost.PostFormAsync(client, "/Account/Register", "/Account/Register", new Dictionary<string, string>
        {
            ["DisplayName"] = "Copy",
            ["Email"] = "new.student@example.test",
            ["Password"] = TestHost.Password,
            ["ConfirmPassword"] = TestHost.Password
        });
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);

        // Wrong password -> generic message (FR-ACC-004).
        var badLogin = await TestHost.PostFormAsync(client, "/Account/Login", "/Account/Login", new Dictionary<string, string>
        {
            ["Email"] = "new.student@example.test",
            ["Password"] = "WrongPassword1"
        });
        Assert.Contains("Invalid login attempt.", await badLogin.Content.ReadAsStringAsync());

        await TestHost.SignInAsync(client, "new.student@example.test");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Registrations/Mine")).StatusCode);

        var logout = await TestHost.PostFormAsync(client, "/Registrations/Mine", "/Account/Logout");
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/Registrations/Mine")).StatusCode);
    }

    [Fact]
    public async Task Participant_CannotUseOrganizerOrAdministratorPages()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var host = TestHost.Create(database, TestData.FixedClock());
        await TestHost.CreateUserAsync(host, "participant@example.test", "Participant");
        var client = TestHost.CreateClient(host);
        await TestHost.SignInAsync(client, "participant@example.test");

        foreach (var url in new[] { "/Events/Manage", "/Events/Create", "/Admin/Events", "/AdminUsers", "/AdminCategories" })
        {
            var response = await client.GetAsync(url);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Contains("/Account/AccessDenied", response.Headers.Location!.ToString());
        }
    }

    [Fact]
    public async Task ForeignOrganizer_GetsNotFound_ForAnotherOrganizersEvent_AndCannotPublishIt()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var host = TestHost.Create(database, TestData.FixedClock());
        var ownerId = await TestHost.CreateUserAsync(host, "owner@example.test", "Owner", RoleNames.Organizer);
        await TestHost.CreateUserAsync(host, "intruder@example.test", "Intruder", RoleNames.Organizer);

        int draftId;
        await using (var context = database.CreateContext())
        {
            var category = await TestData.AddCategoryAsync(context);
            draftId = (await TestData.AddEventAsync(context, ownerId, category.Id, "Owner Secret Draft", EventStatus.Draft)).Id;
        }

        var client = TestHost.CreateClient(host);
        await TestHost.SignInAsync(client, "intruder@example.test");

        foreach (var url in new[] { $"/Events/Edit/{draftId}", $"/Events/Delete/{draftId}", $"/Events/Registrations/{draftId}", $"/Events/Details/{draftId}" })
        {
            var response = await client.GetAsync(url);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.DoesNotContain("Owner Secret Draft", await response.Content.ReadAsStringAsync());
        }

        var publish = await TestHost.PostFormAsync(client, "/Events/Manage", $"/Events/Publish/{draftId}");
        Assert.Equal(HttpStatusCode.NotFound, publish.StatusCode);

        await using var verify = database.CreateContext();
        Assert.Equal(EventStatus.Draft, (await verify.Events.SingleAsync(item => item.Id == draftId)).Status);
    }

    [Fact]
    public async Task Organizer_CreatePublishCancel_OwnedEvent()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var host = TestHost.Create(database, TestData.FixedClock());
        var organizerId = await TestHost.CreateUserAsync(host, "organizer@example.test", "Organizer", RoleNames.Organizer);
        int categoryId;
        await using (var context = database.CreateContext())
        {
            categoryId = (await TestData.AddCategoryAsync(context)).Id;
        }

        var client = TestHost.CreateClient(host);
        await TestHost.SignInAsync(client, "organizer@example.test");

        // Invalid: end before start -> redisplayed form, nothing saved.
        var invalid = await TestHost.PostFormAsync(client, "/Events/Create", "/Events/Create", new Dictionary<string, string>
        {
            ["Title"] = "Bad Times",
            ["Description"] = "Invalid",
            ["CategoryId"] = categoryId.ToString(),
            ["Location"] = "Room 1",
            ["StartDateTime"] = "2026-05-01T12:00",
            ["EndDateTime"] = "2026-05-01T10:00",
            ["Capacity"] = "10"
        });
        Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);

        var created = await TestHost.PostFormAsync(client, "/Events/Create", "/Events/Create", new Dictionary<string, string>
        {
            ["Title"] = "Hackathon",
            ["Description"] = "Build things",
            ["CategoryId"] = categoryId.ToString(),
            ["Location"] = "Lab",
            ["StartDateTime"] = "2026-05-01T09:00",
            ["EndDateTime"] = "2026-05-01T17:00",
            ["Capacity"] = "40"
        });
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);

        await using (var context = database.CreateContext())
        {
            var saved = await context.Events.SingleAsync();
            Assert.Equal("Hackathon", saved.Title);
            Assert.Equal(EventStatus.Draft, saved.Status);
            Assert.Equal(organizerId, saved.OrganizerId);
        }

        int eventId;
        await using (var context = database.CreateContext())
        {
            eventId = await context.Events.Select(item => item.Id).SingleAsync();
        }

        var publish = await TestHost.PostFormAsync(client, "/Events/Manage", $"/Events/Publish/{eventId}");
        Assert.Equal(HttpStatusCode.Redirect, publish.StatusCode);
        Assert.Contains("was published", await client.GetStringAsync(publish.Headers.Location!)); // consumes the TempData message
        Assert.Contains("Hackathon", await client.GetStringAsync("/Events"));

        var cancel = await TestHost.PostFormAsync(client, "/Events/Manage", $"/Events/Cancel/{eventId}");
        Assert.Equal(HttpStatusCode.Redirect, cancel.StatusCode);
        Assert.Contains("was cancelled", await client.GetStringAsync(cancel.Headers.Location!));
        Assert.DoesNotContain("Hackathon", await client.GetStringAsync("/Events"));

        await using var verify = database.CreateContext();
        Assert.Equal(EventStatus.Cancelled, (await verify.Events.SingleAsync()).Status);
    }

    [Fact]
    public async Task Participant_RegistersThroughHttp_DuplicateIsRefused()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var host = TestHost.Create(database, TestData.FixedClock());
        var organizerId = await TestHost.CreateUserAsync(host, "organizer@example.test", "Organizer", RoleNames.Organizer);
        await TestHost.CreateUserAsync(host, "student@example.test", "Student");

        int eventId;
        await using (var context = database.CreateContext())
        {
            var category = await TestData.AddCategoryAsync(context);
            eventId = (await TestData.AddEventAsync(context, organizerId, category.Id, "Open Lab", EventStatus.Published)).Id;
        }

        var client = TestHost.CreateClient(host);
        await TestHost.SignInAsync(client, "student@example.test");

        var fields = new Dictionary<string, string> { ["eventId"] = eventId.ToString() };
        var first = await TestHost.PostFormAsync(client, $"/Events/Details/{eventId}", "/Registrations/Register", fields);
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        var second = await TestHost.PostFormAsync(client, "/Registrations/Mine", "/Registrations/Register", fields);
        Assert.Equal(HttpStatusCode.Redirect, second.StatusCode);

        await using var verify = database.CreateContext();
        Assert.Equal(1, await verify.Registrations.CountAsync(item => item.EventId == eventId));
    }

    [Fact]
    public async Task Post_WithoutAntiforgeryToken_IsRejected()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var host = TestHost.Create(database, TestData.FixedClock());
        await TestHost.CreateUserAsync(host, "student@example.test", "Student");
        var client = TestHost.CreateClient(host);
        await TestHost.SignInAsync(client, "student@example.test");

        var response = await client.PostAsync("/Registrations/Register",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["eventId"] = "1" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Administrator_CanGrantOrganizer_AndManageCategories()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var host = TestHost.Create(database, TestData.FixedClock());
        await TestHost.CreateUserAsync(host, "admin@example.test", "Admin", RoleNames.Administrator);
        var studentId = await TestHost.CreateUserAsync(host, "student@example.test", "Student");
        var client = TestHost.CreateClient(host);
        await TestHost.SignInAsync(client, "admin@example.test");

        var grant = await TestHost.PostFormAsync(client, "/AdminUsers", $"/AdminUsers/GrantOrganizer/{studentId}");
        Assert.Equal(HttpStatusCode.Redirect, grant.StatusCode);

        var create = await TestHost.PostFormAsync(client, "/AdminCategories/Create", "/AdminCategories/Create",
            new Dictionary<string, string> { ["Name"] = "Music" });
        Assert.Equal(HttpStatusCode.Redirect, create.StatusCode);

        var duplicate = await TestHost.PostFormAsync(client, "/AdminCategories/Create", "/AdminCategories/Create",
            new Dictionary<string, string> { ["Name"] = "MUSIC" });
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Contains("already exists", await duplicate.Content.ReadAsStringAsync());

        await using var verify = database.CreateContext();
        Assert.Equal(1, await verify.Categories.CountAsync());
        var organizerRoleId = await verify.Roles.Where(role => role.Name == RoleNames.Organizer).Select(role => role.Id).SingleAsync();
        Assert.True(await verify.UserRoles.AnyAsync(link => link.UserId == studentId && link.RoleId == organizerRoleId));
    }
}
