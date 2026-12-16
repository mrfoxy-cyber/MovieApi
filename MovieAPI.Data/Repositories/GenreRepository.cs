using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Data.Extensions;

namespace MovieAPI.Data.Repositories;

/// <summary>Looks up genres by ID or name and stages changes to the genre catalog.</summary>
/// <remarks>
/// Movie creation accepts a genre name as well as an ID. Resolving both to the same small DTO
/// lets the service check that they agree without loading the genre's movies. A write tracks the
/// genre itself so the unit of work can evaluate its effect on films outside the request.
/// </remarks>
public class GenreRepository(MovieContext context) : IGenreRepository
{
    /// <summary>Keep the ID and name mapping in one expression. EF translates it for reads and the compiled delegate maps staged objects.</summary>
    private static readonly Expression<Func<Genre, GenreDTO>> Projection = genre => new GenreDTO
    {
        Id = genre.Id,
        Name = genre.Name
    };
    private static readonly Func<Genre, GenreDTO> ToDto = Projection.Compile();

    /// <summary>Page by ID so renaming a genre does not move it to a different position in the catalog.</summary>
    public Task<PagedResult<GenreDTO>> GetAllGenresAsync(PagingParameters paging) =>
        context.Genre.AsNoTracking().Select(Projection).OrderBy(genre => genre.Id)
            .ToPagedResultAsync(paging);

    /// <summary>Read the current name for a supplied key so the service can compare it with a name in the same request.</summary>
    public Task<GenreDTO?> GetGenreAsync(int genreId) =>
        context.Genre.AsNoTracking().Where(genre => genre.Id == genreId)
            .Select(Projection).FirstOrDefaultAsync();

    /// <summary>Use SQL equality for name lookup. Database collation determines which variations match.</summary>
    public Task<GenreDTO?> GetGenreByNameAsync(string name) =>
        context.Genre.AsNoTracking().Where(genre => genre.Name == name)
            .Select(Projection).FirstOrDefaultAsync();

    /// <summary>Follow the movie's genre reference in SQL without materializing its details, cast or reviews.</summary>
    public Task<GenreDTO?> GetGenreByMovieIdAsync(int movieId) =>
        context.MovieMetadata.AsNoTracking().Where(movie => movie.Id == movieId)
            .Select(movie => movie.Genre).Select(Projection).SingleOrDefaultAsync();

    /// <summary>Find unused genres by checking for the absence of a referencing movie before paging.</summary>
    /// <remarks>The list is a snapshot. A movie could acquire the genre before deletion, so the save checks references again.</remarks>
    public Task<PagedResult<GenreDTO>> GetGenresWithoutMoviesAsync(PagingParameters paging) =>
        context.Genre.AsNoTracking()
            .Where(genre => !context.MovieMetadata.Any(movie => movie.GenreId == genre.Id))
            .Select(Projection).OrderBy(genre => genre.Id).ToPagedResultAsync(paging);

    /// <summary>Defer mapping the new genre until SQL has assigned its ID. This keeps the save under the caller's transaction.</summary>
    public Func<GenreDTO> StageInsert(string name)
    {
        var genre = new Genre { Name = name.Trim() };
        context.Genre.Add(genre);
        return () => ToDto(genre);
    }

    /// <summary>Rename the existing row so all movie references keep their original genre ID.</summary>
    public async Task<GenreDTO?> StageUpdateAsync(int genreId, string name)
    {
        var genre = await context.Genre.FindAsync(genreId);
        if (genre is null) return null;

        genre.Name = name.Trim();
        return ToDto(genre);
    }

    /// <summary>Stage deletion without loading the entire movie collection. The validator checks remaining references in the same transaction.</summary>
    public async Task<bool> StageDeleteAsync(int genreId)
    {
        var genre = await context.Genre.FindAsync(genreId);
        if (genre is null) return false;

        context.Genre.Remove(genre);
        return true;
    }
}
