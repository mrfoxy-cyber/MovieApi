using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Contracts.Pagination;

namespace MovieAPI.Contracts.Services
{
    /// <summary>Provides movie lookups and edits to callers through application contracts. Presentation selects the response shape for each API version.</summary>
    public interface IMovieService
    {
        Task<PagedResult<MovieDTO>> GetMoviesAsync(string? genre = null, int? year = null, string? actor = null,
            string? title = null, PagingParameters? paging = null, bool withActors = true, bool withReviews = true,
            bool withDetails = true, string? stageName = null, int? actorId = null, int? personId = null,
            string? search = null);
        Task<MovieDTO?> GetMovieByIdAsync(int id, bool withActors = false, bool withReviews = true, bool withDetails = true);
        Task<ServiceResult<bool>> PutMovieDetailsAsync(int id, MovieDetailsUpdateDTO request);
        Task<ServiceResult<bool>> DeleteMovieDetailsAsync(int id);
        Task<ServiceResult<MovieDTO>> CreateMovieAsync(MovieCreateDTO request);
        Task<ServiceResult<MovieDTO>> UpdateMovieAsync(int id, MovieUpdateDTO request);
        /// <summary>Apply typed replacements to one movie. A missing movie takes precedence over an input error recorded by the patch mapper.</summary>
        Task<ServiceResult<MovieDTO>> PatchMovieAsync(int id, MoviePatch patch);
        Task<ServiceResult<bool>> DeleteMovieAsync(int id);
    }
}
