using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.DTOs.Reports;
using MovieAPI.Core.Pagination;
using MovieAPI.Data.Extensions;

namespace MovieAPI.Data.Repositories;

public class ReportRepository(MovieContext context) : IReportRepository
{
    // Use the same joined movie representation as ordinary movie reads.
    private IQueryable<MovieReportDTO> Movies =>
        from movie in new MovieRepository(context).MovieSummaries
        join metadata in context.MovieMetadata.AsNoTracking() on movie.Id equals metadata.Id
        select new MovieReportDTO
        {
            Movie = movie,
            AverageRating = metadata.Reviews.Average(review => (double?)review.Rating),
            ReviewCount = metadata.Reviews.Count
        };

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

    public Task<PagedResult<MovieReportDTO>> GetTopFivePerGenreAsync(PagingParameters paging)
    {
        // Rank within each genre in SQL before applying the response's global pagination.
        // Ties prefer more reviews, then the lowest movie ID. Unrated movies are excluded.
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

        return Movies.Where(row => ids.Contains(row.Movie.Id))
            .OrderBy(row => row.Movie.GenreId).ThenByDescending(row => row.AverageRating)
            .ThenByDescending(row => row.ReviewCount).ThenBy(row => row.Movie.Id)
            .ToPagedResultAsync(paging);
    }

    public Task<PagedResult<GenreReportDTO>> GetAverageRatingsAsync(PagingParameters paging) =>
        Genres.OrderByDescending(row => row.AverageRating).ThenBy(row => row.Genre.Id)
            .ToPagedResultAsync(paging);

    public Task<PagedResult<ActorReportDTO>> GetMostActiveActorsAsync(PagingParameters paging) =>
        (from actor in context.ActorView
         join stored in context.Actor.AsNoTracking() on actor.Id equals stored.Id
         where stored.Movies.Any()
         select new ActorReportDTO { Actor = actor, MovieCount = stored.Movies.Count })
        .OrderByDescending(row => row.MovieCount).ThenBy(row => row.Actor.Id).ToPagedResultAsync(paging);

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

        return Movies.Where(row => ids.Contains(row.Movie.Id))
            .OrderBy(row => row.Movie.Country).ThenBy(row => row.Movie.Id).ToPagedResultAsync(paging);
    }

    public Task<MovieReportDTO?> GetMovieWithMostReviewsAsync() =>
        Movies.Where(row => row.ReviewCount > 0).OrderByDescending(row => row.ReviewCount)
            .ThenBy(row => row.Movie.Id).FirstOrDefaultAsync();

    public Task<PagedResult<GenreReportDTO>> GetPopularGenresAsync(PagingParameters paging) =>
        Genres.OrderByDescending(row => row.MovieCount).ThenBy(row => row.Genre.Id).ToPagedResultAsync(paging);
}
