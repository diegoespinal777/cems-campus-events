using Cems.Models;

namespace Cems.ViewModels;

public class MyRegistrationViewModel
{
    public int RegistrationId { get; set; }

    public int EventId { get; set; }

    public string EventTitle { get; set; } = string.Empty;

    public string Location { get; set; } = string.Empty;

    public DateTime StartDateTime { get; set; }

    public EventStatus Status { get; set; }

    public DateTime RegisteredAt { get; set; }

    public bool CanCancel { get; set; }
}
