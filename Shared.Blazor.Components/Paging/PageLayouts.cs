namespace Shared.Blazor.Components.Paging;

/// <summary>Returns page numbers in display order. A null draws an ellipsis.</summary>
public delegate IEnumerable<int?> PageLayout(int currentPage, int totalPages, int slots);

public static class PageLayouts
{
    // No numbered buttons. The pager shows the current position between two arrows.
    public static IEnumerable<int?> Compact(int current, int total, int slots) => [];

    public static IEnumerable<int?> AroundCurrent(int current, int total, int slots)
    {
        // All pages fit, including the case where there are only two.
        if (total <= slots)
        {
            for (var i = 1L; i <= total; i++) yield return (int)i;
            yield break;
        }

        // Use the compact label until the current page and two neighbors fit.
        if (slots < 3) yield break;

        var sideWidth = (slots - 1) / 2;
        var width = sideWidth + 1 + sideWidth;
        var start = Math.Clamp(current - sideWidth, 1, total - width + 1);
        var end = start + (width - 1);

        // Endpoints and both possible gaps need at least five positions.
        for (long page = start; page <= end; page++)
        {
            if (width < 5) yield return (int)page;
            else if (page == start) yield return 1;
            else if (page == end) yield return total;
            else if (page == start + 1 && start > 1) yield return null;
            else if (page == end - 1 && end < total) yield return null;
            else yield return (int)page;
        }
    }
}
