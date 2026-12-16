using MovieAPI.Contracts.DTOs;

namespace MovieAPI.Contracts.ServiceResults;

public abstract record ReviewLookupResult
{
    private ReviewLookupResult() { }

    public sealed record Active(ReviewDTO Review) : ReviewLookupResult;
    public sealed record Archived : ReviewLookupResult;
    public sealed record NotFound : ReviewLookupResult;
}
