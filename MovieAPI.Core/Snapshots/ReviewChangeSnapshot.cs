namespace MovieAPI.Core.Snapshots;

public sealed class ReviewChangeSnapshot(int? previousMovieId, int? movieId, bool wasArchived, bool isArchived)
{
    public int? PreviousMovieId { get; } = previousMovieId;
    public int? MovieId { get; } = movieId;
    public bool WasArchived { get; } = wasArchived;
    public bool IsArchived { get; } = isArchived;
}
