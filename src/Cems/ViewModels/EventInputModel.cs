using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Cems.ViewModels;

/// <summary>
/// Allowlisted form contract (over-posting defense): Id, Status, OrganizerId and CreatedAt are
/// never bound from the browser; the server assigns them.
/// </summary>
public class EventInputModel : IValidatableObject
{
    [Required]
    [StringLength(200)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [StringLength(4000)]
    public string Description { get; set; } = string.Empty;

    [Required(ErrorMessage = "Select a Category.")]
    [Range(1, int.MaxValue, ErrorMessage = "Select a Category.")]
    [Display(Name = "Category")]
    public int? CategoryId { get; set; }

    [Required]
    [StringLength(200)]
    public string Location { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.DateTime)]
    [Display(Name = "Start date and time")]
    public DateTime? StartDateTime { get; set; }

    [Required]
    [DataType(DataType.DateTime)]
    [Display(Name = "End date and time")]
    public DateTime? EndDateTime { get; set; }

    [Required]
    [Range(1, 100000, ErrorMessage = "Capacity must be a whole number greater than zero.")]
    public int? Capacity { get; set; }

    public IReadOnlyList<SelectListItem> CategoryOptions { get; set; } = Array.Empty<SelectListItem>();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // BR-EVT-001
        if (StartDateTime.HasValue && EndDateTime.HasValue && StartDateTime.Value >= EndDateTime.Value)
        {
            yield return new ValidationResult("End date and time must be after the start date and time.",
                new[] { nameof(EndDateTime) });
        }
    }
}
