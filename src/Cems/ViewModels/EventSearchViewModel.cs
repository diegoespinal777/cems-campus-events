using Cems.Models;

namespace Cems.ViewModels;

public class EventSearchViewModel
{
    public IReadOnlyList<Event> Events { get; set; } = Array.Empty<Event>();

    public IReadOnlyList<Category> Categories { get; set; } = Array.Empty<Category>();

    public string? Search { get; set; }

    public int? CategoryId { get; set; }

    public int CurrentPage { get; set; } = 1;

    public int PageSize { get; set; }

    public IReadOnlyList<int> PageSizeOptions { get; set; } = Array.Empty<int>();

    public int TotalCount { get; set; }

    public int TotalPages { get; set; }

    public int FirstItemNumber => TotalCount == 0 ? 0 : ((CurrentPage - 1) * PageSize) + 1;

    public int LastItemNumber => Math.Min(CurrentPage * PageSize, TotalCount);

    public bool HasPreviousPage => CurrentPage > 1;

    public bool HasNextPage => CurrentPage < TotalPages;
}
