using Cems.Models;

namespace Cems.ViewModels;

public class ManageEventsViewModel
{
    public IReadOnlyList<ManageEventRow> Events { get; set; } = Array.Empty<ManageEventRow>();
}

public class ManageEventRow
{
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string CategoryName { get; set; } = string.Empty;

    public string Location { get; set; } = string.Empty;

    public DateTime StartDateTime { get; set; }

    public EventStatus Status { get; set; }

    public int Capacity { get; set; }

    public int RegistrationCount { get; set; }

    public bool HasStarted { get; set; }

    public bool CanEdit => Status != EventStatus.Cancelled && !(Status == EventStatus.Published && HasStarted);

    public bool CanPublish => Status == EventStatus.Draft && !HasStarted;

    public bool CanCancel => Status == EventStatus.Published && !HasStarted;

    public bool CanDelete => Status == EventStatus.Draft && RegistrationCount == 0;
}
