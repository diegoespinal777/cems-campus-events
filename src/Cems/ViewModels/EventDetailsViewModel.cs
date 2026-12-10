using Cems.Models;

namespace Cems.ViewModels;

public class EventDetailsViewModel
{
    public Event EventItem { get; set; } = null!;

    public int CurrentRegistrationCount { get; set; }

    public int RemainingCapacity { get; set; }

    public bool HasStarted { get; set; }

    public bool IsCurrentUserRegistered { get; set; }

    public int? CurrentUserRegistrationId { get; set; }

    /// <summary>True only for a Published, not-yet-started Event with free places.</summary>
    public bool IsRegistrationOpen =>
        EventItem.Status == EventStatus.Published && !HasStarted && RemainingCapacity > 0;
}
