using Cems.Models;
using Cems.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cems.Tests;

/// <summary>UC-003 / UC-004 business rules against a real SQL Server database (AC-010).</summary>
public class RegistrationServiceTests
{
    private static RegistrationService CreateService(Cems.Data.ApplicationDbContext context)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Application:TimeZone"] = "America/Puerto_Rico" })
            .Build();
        var clock = new ApplicationClock(TestData.FixedClock(), configuration);
        return new RegistrationService(context, clock, NullLogger<RegistrationService>.Instance);
    }

    private static async Task<(string OrganizerId, int CategoryId)> SeedBaseAsync(IsolatedSqlServerDatabase database)
    {
        await using var context = database.CreateContext();
        var organizer = await TestData.AddUserAsync(context, "organizer", "Organizer");
        await TestData.AddUserAsync(context, "student1", "Student One");
        await TestData.AddUserAsync(context, "student2", "Student Two");
        var category = await TestData.AddCategoryAsync(context);
        return (organizer.Id, category.Id);
    }

    [Fact]
    public async Task Register_PublishedFutureEventWithSpace_CreatesOneRegistration()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var (organizerId, categoryId) = await SeedBaseAsync(database);
        await using var setup = database.CreateContext();
        var eventItem = await TestData.AddEventAsync(setup, organizerId, categoryId, "Open Event", EventStatus.Published);

        await using var context = database.CreateContext();
        var result = await CreateService(context).TryRegisterAsync("student1", eventItem.Id);

        Assert.Equal(RegistrationAttemptStatus.Success, result);
        await using var verify = database.CreateContext();
        Assert.Equal(1, await verify.Registrations.CountAsync(item => item.EventId == eventItem.Id));
    }

    [Fact]
    public async Task Register_Twice_SecondAttemptIsDuplicateAndCountDoesNotIncrease()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var (organizerId, categoryId) = await SeedBaseAsync(database);
        await using var setup = database.CreateContext();
        var eventItem = await TestData.AddEventAsync(setup, organizerId, categoryId, "Open Event", EventStatus.Published);

        await using (var first = database.CreateContext())
        {
            Assert.Equal(RegistrationAttemptStatus.Success, await CreateService(first).TryRegisterAsync("student1", eventItem.Id));
        }

        await using (var second = database.CreateContext())
        {
            Assert.Equal(RegistrationAttemptStatus.Duplicate, await CreateService(second).TryRegisterAsync("student1", eventItem.Id));
        }

        await using var verify = database.CreateContext();
        Assert.Equal(1, await verify.Registrations.CountAsync(item => item.EventId == eventItem.Id));
    }

    [Fact]
    public async Task Database_UniqueIndex_RejectsDuplicateRegistrationRow()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var (organizerId, categoryId) = await SeedBaseAsync(database);
        await using var context = database.CreateContext();
        var eventItem = await TestData.AddEventAsync(context, organizerId, categoryId, "Open Event", EventStatus.Published);

        context.Registrations.Add(new Registration { UserId = "student1", EventId = eventItem.Id, CreatedAt = TestData.LocalNow });
        await context.SaveChangesAsync();
        context.Registrations.Add(new Registration { UserId = "student1", EventId = eventItem.Id, CreatedAt = TestData.LocalNow });

        // Defense in depth: even bypassing the application check, SQL Server refuses the duplicate.
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task Register_WhenFull_IsRefused()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var (organizerId, categoryId) = await SeedBaseAsync(database);
        await using var setup = database.CreateContext();
        var eventItem = await TestData.AddEventAsync(setup, organizerId, categoryId, "One Seat", EventStatus.Published, capacity: 1);

        await using (var first = database.CreateContext())
        {
            Assert.Equal(RegistrationAttemptStatus.Success, await CreateService(first).TryRegisterAsync("student1", eventItem.Id));
        }

        await using var second = database.CreateContext();
        Assert.Equal(RegistrationAttemptStatus.Full, await CreateService(second).TryRegisterAsync("student2", eventItem.Id));
    }

    [Theory]
    [InlineData(EventStatus.Draft, 5)]
    [InlineData(EventStatus.Cancelled, 5)]
    [InlineData(EventStatus.Published, -1)]
    [InlineData(EventStatus.Published, 0)]
    public async Task Register_IneligibleEvent_IsUnavailable(EventStatus status, int daysFromNow)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var (organizerId, categoryId) = await SeedBaseAsync(database);
        await using var setup = database.CreateContext();
        // daysFromNow = 0 means the Event starts exactly "now" (already started).
        var eventItem = await TestData.AddEventAsync(setup, organizerId, categoryId, "Closed", status, daysFromNow);

        await using var context = database.CreateContext();
        var result = await CreateService(context).TryRegisterAsync("student1", eventItem.Id);

        Assert.Equal(RegistrationAttemptStatus.Unavailable, result);
        await using var verify = database.CreateContext();
        Assert.Equal(0, await verify.Registrations.CountAsync());
    }

    [Fact]
    public async Task ConcurrentRequests_ForLastSeat_OnlyOneSucceeds()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var (organizerId, categoryId) = await SeedBaseAsync(database);
        await using var setup = database.CreateContext();
        var eventItem = await TestData.AddEventAsync(setup, organizerId, categoryId, "Last Seat", EventStatus.Published, capacity: 1);

        await using var contextA = database.CreateContext();
        await using var contextB = database.CreateContext();

        var results = await Task.WhenAll(
            CreateService(contextA).TryRegisterAsync("student1", eventItem.Id),
            CreateService(contextB).TryRegisterAsync("student2", eventItem.Id));

        Assert.Single(results, result => result == RegistrationAttemptStatus.Success);
        Assert.Single(results, result => result == RegistrationAttemptStatus.Full);

        await using var verify = database.CreateContext();
        Assert.Equal(1, await verify.Registrations.CountAsync(item => item.EventId == eventItem.Id));
    }

    [Fact]
    public async Task Cancel_OwnRegistration_ReleasesCapacityForAnotherParticipant()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var (organizerId, categoryId) = await SeedBaseAsync(database);
        await using var setup = database.CreateContext();
        var eventItem = await TestData.AddEventAsync(setup, organizerId, categoryId, "One Seat", EventStatus.Published, capacity: 1);

        await using (var context = database.CreateContext())
        {
            Assert.Equal(RegistrationAttemptStatus.Success, await CreateService(context).TryRegisterAsync("student1", eventItem.Id));
        }

        int registrationId;
        await using (var lookup = database.CreateContext())
        {
            registrationId = await lookup.Registrations.Where(item => item.UserId == "student1").Select(item => item.Id).SingleAsync();
        }

        await using (var context = database.CreateContext())
        {
            Assert.Equal(RegistrationCancelStatus.Success, await CreateService(context).CancelAsync("student1", registrationId));
        }

        await using var again = database.CreateContext();
        Assert.Equal(RegistrationAttemptStatus.Success, await CreateService(again).TryRegisterAsync("student2", eventItem.Id));
    }

    [Fact]
    public async Task Cancel_AnotherParticipantsRegistration_IsNotFoundAndNothingChanges()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var (organizerId, categoryId) = await SeedBaseAsync(database);
        await using var setup = database.CreateContext();
        var eventItem = await TestData.AddEventAsync(setup, organizerId, categoryId, "Open Event", EventStatus.Published);
        setup.Registrations.Add(new Registration { UserId = "student1", EventId = eventItem.Id, CreatedAt = TestData.LocalNow });
        await setup.SaveChangesAsync();
        var registrationId = await setup.Registrations.Select(item => item.Id).SingleAsync();

        await using var context = database.CreateContext();
        var result = await CreateService(context).CancelAsync("student2", registrationId);

        Assert.Equal(RegistrationCancelStatus.NotFound, result);
        await using var verify = database.CreateContext();
        Assert.Equal(1, await verify.Registrations.CountAsync());
    }

    [Fact]
    public async Task Category_NamesAreUniqueIgnoringCase()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await TestData.AddCategoryAsync(context, "Music");

        context.Categories.Add(new Category { Name = "music" });

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }
}
