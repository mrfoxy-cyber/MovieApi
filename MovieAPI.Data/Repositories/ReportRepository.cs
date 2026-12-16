using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.DTOs.Reports;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Data.Extensions;

namespace MovieAPI.Data.Repositories;

/// <summary>Builds read-only SQL queries for the v2 reports.</summary>
/// <remarks>
/// EF composes the projections, ordering and paging before execution. Two reports use SQL Server
/// ROW_NUMBER window functions to select winners within each group. This avoids loading the catalog into C#
/// but ties those queries to SQL Server and can require sorting many rows even for a small page.
/// Aggregates are computed on demand so inserts, deletions and genre changes require no stored
/// totals to maintain. Repeated reads pay the aggregation cost again as review history grows.
/// </remarks>
public class ReportRepository(MovieContext context) : IReportRepository
{
    private readonly MovieRepository movies = new(context);

    /// <summary>A movie’s average is the sum of its retained ratings divided by their count. An unrated movie has count zero and a null mean.</summary>
    /// <remarks>
    /// Casting to nullable double preserves fractional averages and represents an empty set as null.
    /// Do not average the nested list. LoadRelatedDataAsync only includes active reviews there.
    /// Archiving leaves the mean unchanged. Explicit deletion removes that score from both sum and count.
    /// </remarks>
    private IQueryable<MovieReportDTO> Movies =>
        from movie in movies.MovieSummaries
        join metadata in context.MovieMetadata.AsNoTracking() on movie.Id equals metadata.Id
        select new MovieReportDTO
        {
            Movie = movie,
            AverageRating = metadata.Reviews.Average(review => (double?)review.Rating),
            ReviewCount = metadata.Reviews.Count
        };

    /// <summary>Aggregate individual ratings over movies currently assigned to each genre.</summary>
    /// <remarks>
    /// A film rated 5 once and one rated 1 three times give (5 + 1 + 1 + 1) / 4 = 2.
    /// Averaging the two film means would give 3 and weight each film equally. The chosen rule
    /// weights each review equally, so heavily reviewed films have more influence. Unrated films
    /// increase MovieCount only. Moving a film moves its retained ratings to the new genre.
    /// </remarks>
    private IQueryable<GenreReportDTO> Genres => context.Genre.AsNoTracking().Select(genre => new GenreReportDTO
    {
        Genre = new GenreDTO { Id = genre.Id, Name = genre.Name },
        MovieCount = context.MovieMetadata.Count(movie => movie.GenreId == genre.Id),
        ReviewCount = context.Review.Count(review =>
            context.MovieMetadata.Any(movie => movie.Id == review.MovieId && movie.GenreId == genre.Id)),
        AverageRating = context.Review.Where(review =>
            context.MovieMetadata.Any(movie => movie.Id == review.MovieId && movie.GenreId == genre.Id))
            .Average(review => (double?)review.Rating)
    });

    /// <summary>Take up to five rated films per genre, ordered by average rating, then review count, then lowest movie ID.</summary>
    /// <remarks>One perfect rating can beat hundreds averaging 4.9. Paging the combined list by genre ID can split a genre across pages.</remarks>
    public Task<PagedResult<MovieReportDTO>> GetTopFivePerGenreAsync(PagingParameters paging)
    {
        // INNER JOIN excludes unrated movies. ROW_NUMBER caps each genre at five even on ties.
        // The float cast keeps fractional scores. There is no minimum sample size or confidence adjustment.
        // Repeat the tie-breakers outside the window because window order does not order the final page.
        var ids = context.Database.SqlQuery<int>($"""
            SELECT ranked.Id AS Value
            FROM (
                SELECT movie.Id,
                    ROW_NUMBER() OVER (
                        PARTITION BY movie.GenreId
                        ORDER BY AVG(CAST(review.Rating AS float)) DESC, COUNT(*) DESC, movie.Id
                    ) AS Position
                FROM dbo.MovieMetadata AS movie
                INNER JOIN dbo.Review AS review ON review.MovieId = movie.Id
                GROUP BY movie.Id, movie.GenreId
            ) AS ranked
            WHERE ranked.Position <= 5
            """);

        var query = Movies.Where(row => ids.Contains(row.Movie.Id))
            .OrderBy(row => row.Movie.GenreId).ThenByDescending(row => row.AverageRating)
            .ThenByDescending(row => row.ReviewCount).ThenBy(row => row.Movie.Id);
        return GetMoviePageAsync(query, paging);
    }

    /// <summary>Highest review-weighted mean first, then lowest genre ID. Genres without ratings appear last.</summary>
    public Task<PagedResult<GenreReportDTO>> GetAverageRatingsAsync(PagingParameters paging) =>
        Genres.OrderByDescending(row => row.AverageRating).ThenBy(row => row.Genre.Id)
            .ToPagedResultAsync(paging);

    /// <summary>Most movie credits first, then lowest actor ID. Exclude actors without credits. Two aliases can split one person's credits.</summary>
    public Task<PagedResult<ActorReportDTO>> GetMostActiveActorsAsync(PagingParameters paging) =>
        (from actor in context.ActorView
         join stored in context.Actor.AsNoTracking() on actor.Id equals stored.Id
         where stored.Movies.Any()
         select new ActorReportDTO { Actor = actor, MovieCount = stored.Movies.Count })
        .OrderByDescending(row => row.MovieCount).ThenBy(row => row.Actor.Id).ToPagedResultAsync(paging);

    /// <summary>Longest film per country, then lowest movie ID. Order by country and skip missing or blank values. SQL collation compares stored names without resolving aliases.</summary>
    public Task<PagedResult<MovieReportDTO>> GetLongestPerCountryAsync(PagingParameters paging)
    {
        var ids = context.Database.SqlQuery<int>($"""
            SELECT ranked.Id AS Value
            FROM (
                SELECT Id, ROW_NUMBER() OVER (PARTITION BY Country ORDER BY Duration DESC, Id) AS Position
                FROM dbo.MovieMetadata
                WHERE Country IS NOT NULL AND LTRIM(RTRIM(Country)) <> ''
            ) AS ranked
            WHERE ranked.Position = 1
            """);

        var query = Movies.Where(row => ids.Contains(row.Movie.Id))
            .OrderBy(row => row.Movie.Country).ThenBy(row => row.Movie.Id);
        return GetMoviePageAsync(query, paging);
    }

    /// <summary>Return the film with the most retained reviews, then lowest movie ID. No paging. A null result lets the controller return 404 when no reviews exist.</summary>
    public async Task<MovieReportDTO?> GetMovieWithMostReviewsAsync()
    {
        var result = await Movies.Where(row => row.ReviewCount > 0).OrderByDescending(row => row.ReviewCount)
            .ThenBy(row => row.Movie.Id).FirstOrDefaultAsync();
        if (result is not null) await movies.LoadRelatedDataAsync([result.Movie]);
        return result;
    }

    /// <summary>Count and page first, then load cast and active reviews in two batches for the selected IDs.</summary>
    /// <remarks>
    /// This avoids one query per film and avoids multiplying each rating by the cast size in a join.
    /// The separate reads can observe concurrent edits. Stable ordering resolves ties but cannot freeze
    /// an offset-based page while rows are being added, removed or reranked.
    /// </remarks>
    private async Task<PagedResult<MovieReportDTO>> GetMoviePageAsync(
        IOrderedQueryable<MovieReportDTO> query, PagingParameters paging)
    {
        var page = await query.ToPagedResultAsync(paging);
        await movies.LoadRelatedDataAsync(page.Items.Select(row => row.Movie).ToArray());
        return page;
    }

    /// <summary>Most films first, then lowest genre ID. Include empty genres. Popularity measures catalog size because viewing figures are unavailable.</summary>
    public Task<PagedResult<GenreReportDTO>> GetPopularGenresAsync(PagingParameters paging) =>
        Genres.OrderByDescending(row => row.MovieCount).ThenBy(row => row.Genre.Id).ToPagedResultAsync(paging);
}
