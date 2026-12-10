using Cems.Data;
using Cems.Models;
using Microsoft.EntityFrameworkCore;

namespace Cems.Services;

/// <summary>
/// Loads one Event row with UPDLOCK + HOLDLOCK inside the caller's transaction. Any other request
/// that wants to change the same Event (register, cancel, edit capacity, publish...) waits until
/// the first transaction commits or rolls back. This is what protects the final seat.
/// </summary>
public static class EventWriteLock
{
    public static Task<Event?> LoadAsync(ApplicationDbContext context, int eventId)
    {
        return context.Events.FromSqlInterpolated($@"
            SELECT * FROM [Events] WITH (UPDLOCK, HOLDLOCK)
            WHERE [Id] = {eventId}").SingleOrDefaultAsync();
    }
}
