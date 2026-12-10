using Cems.Models;

namespace Cems.ViewModels;

// Page-level retrieval state; no role or ownership claims are taken from the browser.
public class AdminEventsViewModel
{
    public IReadOnlyList<AdminEventRow> Events { get; set; } = Array.Empty<AdminEventRow>();

    public int TotalCount { get; set; }

    public int CurrentPage { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public int TotalPages { get; set; }

    public IReadOnlyList<int> PageSizeOptions { get; set; } = new[] { 10, 25, 50 };

    public int FirstItemNumber => TotalCount == 0 ? 0 : ((CurrentPage - 1) * PageSize) + 1;

    public int LastItemNumber => Math.Min(CurrentPage * PageSize, TotalCount);
}

public class AdminEventRow
{
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string OrganizerName { get; set; } = string.Empty;

    public string CategoryName { get; set; } = string.Empty;

    public DateTime StartDateTime { get; set; }

    public EventStatus Status { get; set; }

    public int Capacity { get; set; }

    public int RegistrationCount { get; set; }

    public bool HasStarted { get; set; }

    public bool CanCancel => Status == EventStatus.Published && !HasStarted;
}
