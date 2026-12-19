using MovieAPI.Core.Models;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.DTOs;

namespace MovieAPI.Contracts.Repositories
{
    /// <summary>Reads movie projections and stages changes for the unit of work to save.</summary>
    public interface IMovieRepository
    {
        /// <summary>Lock the movie and check the credit. Null means the movie does not exist.</summary>
        Task<bool?> GetForCastAssignmentAsync(int movieId, int actorId);
        Task<bool> AnyAsync(int id);
        Task<PagedResult<MovieDTO>> GetFilteredAsync(string? genre, int? year, string? actor, string? title,
            PagingParameters paging, bool withActors = true, bool withReviews = true, bool withDetails = true,
            string? stageName = null, int? actorId = null, int? personId = null, string? search = null);
        Task<MovieDTO?> GetSummaryAsync(int id);
        Task<int> CountActiveReviewsAsync(int id);
        Task LoadRelatedDataAsync(IReadOnlyList<MovieDTO> movies, bool withActors = true, bool withReviews = true,
            int? personId = null);
        Task<MovieDTO?> GetWithActorsAsync(int id);
        Task<MovieDTO?> GetDetailsAsync(int id, bool withActors = true, bool withReviews = true, bool withDetails = true);
        Task<Languages?> GetLanguageAsync(int id);
        Task<Currencies?> GetCurrencyAsync(int id);
        /// <summary>Stage a new movie and return a function that reads its generated ID after saving.</summary>
        Func<int> StageInsert(IMovieWrite proposed);
        /// <summary>Stage metadata changes. Movie PUT passes false for updateDetails. PATCH passes true only when it targets existing details.</summary>
        Task StageUpdateAsync(IMovieWrite proposed, bool updateDetails = true);
        /// <summary>Stage a complete set of details and its budget.</summary>
        /// <returns>True for the first details row or false for a replacement. Both outcomes require a save.</returns>
        Task<bool> StagePutDetailsAsync(int id, MovieDetailsWrite request);
        Task<bool> StageDeleteDetailsAsync(int id);
        Task<bool> StageDeleteAsync(int id);

    }
}
