using System.ComponentModel.DataAnnotations;

namespace MovieAPI.Contracts.Pagination;

public class PagingParameters
{
    private int _pageSize = 10;

    [Range(1, int.MaxValue)]
    public int Page { get; set; } = 1;

    [Range(1, 100)]
    public int PageSize
    {
        get => _pageSize;
        set => _pageSize = Math.Min(value, 100);
    }
}