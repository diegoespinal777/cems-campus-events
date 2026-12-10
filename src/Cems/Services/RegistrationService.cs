using Cems.Data;
using Cems.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Cems.Services;

public enum RegistrationAttemptStatus
{
    Success,
    EventNotFound,
    Unavailable,
    Duplicate,
    Full
}

public enum RegistrationCancelStatus
{
    Success,
    NotFound,
    EventStarted
}

public class RegistrationService
{
    private readonly ApplicationDbContext _context;
    private readonly ApplicationClock _clock;
    private readonly ILogger<RegistrationService> _logger;

    public RegistrationService(ApplicationDbContext context, ApplicationClock clock, ILogger<RegistrationService> logger)
    {
        _context = context;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// UC-003. All checks run against the locked Event row inside one transaction:
    /// status/time (BR-REG-004) -> duplicate (BR-REG-002) -> capacity (BR-REG-003) -> insert.
    /// </summary>
    public async Task<RegistrationAttemptStatus> TryRegisterAsync(string userId, int eventId)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();

        var eventItem = await EventWriteLock.LoadAsync(_context, eventId);

        if (eventItem is null)
        {
            await transaction.RollbackAsync();
            return RegistrationAttemptStatus.EventNotFound;
        }

        var now = _clock.Now;

        if (eventItem.Status != EventStatus.Published || eventItem.StartDateTime <= now)
        {
            await transaction.RollbackAsync();
            return RegistrationAttemptStatus.Unavailable;
        }

        var alreadyRegistered = await _context.Registrations.AnyAsync(registration =>
            registration.UserId == userId && registration.EventId == eventId);

        if (alreadyRegistered)
        {
            await transaction.RollbackAsync();
            return RegistrationAttemptStatus.Duplicate;
        }

        var currentRegistrationCount = await _context.Registrations.CountAsync(registration =>
            registration.EventId == eventId);

        if (currentRegistrationCount >= eventItem.Capacity)
        {
            await transaction.RollbackAsync();
            return RegistrationAttemptStatus.Full;
        }

        _context.Registrations.Add(new Registration
        {
            UserId = userId,
            EventId = eventId,
            CreatedAt = now
        });

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return RegistrationAttemptStatus.Success;
        }
        catch (DbUpdateException exception) when (IsUniqueRegistrationViolation(exception))
        {
            // Database-level guard (unique index UserId+EventId) caught a duplicate that slipped past the check.
            await transaction.RollbackAsync();
            _context.ChangeTracker.Clear();
            _logger.LogWarning("Duplicate registration rejected by the unique index for Event {EventId}.", eventId);
            return RegistrationAttemptStatus.Duplicate;
        }
    }

    /// <summary>UC-004. Only the owner may cancel, and only before the Event starts.</summary>
    public async Task<RegistrationCancelStatus> CancelAsync(string userId, int registrationId)
    {
        var target = await _context.Registrations.AsNoTracking()
            .Where(item => item.Id == registrationId && item.UserId == userId)
            .Select(item => new { item.EventId })
            .SingleOrDefaultAsync();

        if (target is null)
        {
            return RegistrationCancelStatus.NotFound;
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();

        var eventItem = await EventWriteLock.LoadAsync(_context, target.EventId);

        var registration = eventItem is null
            ? null
            : await _context.Registrations.SingleOrDefaultAsync(item =>
                item.Id == registrationId && item.UserId == userId && item.EventId == eventItem.Id);

        if (eventItem is null || registration is null)
        {
            await transaction.RollbackAsync();
            return RegistrationCancelStatus.NotFound;
        }

        if (eventItem.StartDateTime <= _clock.Now)
        {
            await transaction.RollbackAsync();
            return RegistrationCancelStatus.EventStarted;
        }

        _context.Registrations.Remove(registration);
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        return RegistrationCancelStatus.Success;
    }

    private static bool IsUniqueRegistrationViolation(DbUpdateException exception)
    {
        return exception.InnerException is SqlException sqlException &&
            (sqlException.Number == 2601 || sqlException.Number == 2627);
    }
}
