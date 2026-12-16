namespace MovieAPI.Core.Snapshots;

/// <summary>The saved movie values used to check documentary limits before commit.</summary>
public sealed record MovieLimitSnapshot
{
    public int MovieId { get; }
    public string Genre { get; }
    public int? CastSize { get; }
    public MovieBudgetSnapshot? Budget { get; }

    public MovieLimitSnapshot(int movieId, string genre, int? castSize, MovieBudgetSnapshot? budget)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(movieId);
        ArgumentException.ThrowIfNullOrWhiteSpace(genre);
        if (castSize.HasValue) ArgumentOutOfRangeException.ThrowIfNegative(castSize.Value);

        MovieId = movieId;
        Genre = genre;
        CastSize = castSize;
        Budget = budget;
    }
}
