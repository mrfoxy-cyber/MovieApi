using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Data.Extensions;

namespace MovieAPI.Data.Repositories;

public class GenreRepository(MovieContext context) : IGenreRepository
{
    private static readonly Expression<Func<Genre, GenreDTO>> Projection = genre => new GenreDTO
    {
        Id = genre.Id,
        Name = genre.Name
    };
    private static readonly Func<Genre, GenreDTO> ToDto = Projection.Compile();

    public Task<PagedResult<GenreDTO>> GetAllGenresAsync(PagingParameters paging) =>
        context.Genre.AsNoTracking().Select(Projection).OrderBy(genre => genre.Id)
            .ToPagedResultAsync(paging);

    // A rename affects every movie in the genre. Return the extremes per currency,
    // including movies without a budget, so the service can check both limits.
    public Task<List<GenreMovieStats>> GetMovieStatsByCurrencyAsync(int genreId) =>
        context.MovieMetadata.Where(movie => movie.GenreId == genreId)
            .GroupBy(movie => movie.Details == null ? null : movie.Details.Budget.Currency.Name)
            .Select(group => new GenreMovieStats(
                group.Max(movie => movie.Actors.Count),
                group.Max(movie => movie.Details == null ? (decimal?)null : movie.Details.Budget.Amount),
                group.Key))
            .ToListAsync();

    public Task<GenreDTO?> GetGenreAsync(int genreId) =>
        context.Genre.AsNoTracking().Where(genre => genre.Id == genreId)
            .Select(Projection).FirstOrDefaultAsync();

    public Task<GenreDTO?> GetGenreByNameAsync(string name) =>
        context.Genre.AsNoTracking().Where(genre => genre.Name == name)
            .Select(Projection).FirstOrDefaultAsync();

    public Task<GenreDTO?> GetGenreByMovieIdAsync(int movieId) =>
        context.MovieMetadata.AsNoTracking().Where(movie => movie.Id == movieId)
            .Select(movie => movie.Genre).Select(Projection).SingleOrDefaultAsync();

    public Task<PagedResult<GenreDTO>> GetGenresWithoutMoviesAsync(PagingParameters paging) =>
        context.Genre.AsNoTracking()
            .Where(genre => !context.MovieMetadata.Any(movie => movie.GenreId == genre.Id))
            .Select(Projection).OrderBy(genre => genre.Id).ToPagedResultAsync(paging);

    public Func<GenreDTO> StageInsert(GenreWriteDTO request)
    {
        var genre = new Genre { Name = request.Name };
        context.Genre.Add(genre);
        // Build the DTO after saving, when the database has assigned the ID.
        return () => ToDto(genre);
    }

    public async Task<GenreDTO?> StageUpdateAsync(int genreId, GenreWriteDTO request)
    {
        var genre = await context.Genre.FindAsync(genreId);
        if (genre is null) return null;

        genre.Name = request.Name;
        return ToDto(genre);
    }

    public async Task<bool> StageDeleteAsync(int genreId)
    {
        var genre = await context.Genre.FindAsync(genreId);
        if (genre is null) return false;

        context.Genre.Remove(genre);
        return true;
    }
}
