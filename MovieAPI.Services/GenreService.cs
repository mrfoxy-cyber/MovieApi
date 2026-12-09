using System;
using System.Collections.Generic;
using System.Text;

using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.ServiceResults;

namespace MovieAPI.Services
{
    public class GenreService(IUnitOfwork unitOfWork) : IGenreService
    {
        public async Task<IEnumerable<GenreDTO>> GetAllGenresAsync()
        {
            var genres = await unitOfWork.Genres.GetAllGenresAsync();
            return genres.Select(DtoMapper.ToGenreDTO).ToList();
        }

        public async Task<GenreDTO?> GetGenreByIdAsync(int id)
        {
            var genre = await unitOfWork.Genres.GetGenreAsync(id);
            return genre is null ? null : DtoMapper.ToGenreDTO(genre);
        }

        public async Task<ServiceResult<GenreDTO>> CreateGenreAsync(GenreWriteDTO request)
        {
            if (string.IsNullOrWhiteSpace(request.Name))
            {
                return ServiceResult<GenreDTO>.Failure(ServiceError.Validation,
                    "A genre name is required.", nameof(request.Name));
            }

            var genre = new Genre { Name = request.Name.Trim() };
            unitOfWork.Genres.StageGenreAddition(genre);
            await unitOfWork.SaveChangesAsync();
            return ServiceResult<GenreDTO>.Success(DtoMapper.ToGenreDTO(genre));
        }

        public async Task<ServiceResult<GenreDTO>> UpdateGenreAsync(int id, GenreWriteDTO request)
        {
            var genre = await unitOfWork.Genres.GetGenreAsync(id);
            if (genre is null)
            {
                return ServiceResult<GenreDTO>.Failure(ServiceError.NotFound, "The genre does not exist.");
            }

            if (string.IsNullOrWhiteSpace(request.Name))
            {
                return ServiceResult<GenreDTO>.Failure(ServiceError.Validation,
                    "A genre name is required.", nameof(request.Name));
            }

            genre.Name = request.Name.Trim();
            await unitOfWork.SaveChangesAsync();
            return ServiceResult<GenreDTO>.Success(DtoMapper.ToGenreDTO(genre));
        }

        public async Task<ServiceResult<bool>> DeleteGenreAsync(int id)
        {
            var genre = await unitOfWork.Genres.GetGenreAsync(id);
            if (genre is null)
            {
                return ServiceResult<bool>.Failure(ServiceError.NotFound, "The genre does not exist.");
            }

            if (await unitOfWork.Movies.AnyByGenreAsync(id))
            {
                return ServiceResult<bool>.Failure(ServiceError.Conflict,
                    "The genre is used by one or more movies and cannot be deleted.");
            }

            unitOfWork.Genres.MarkGenreForDeletion(genre);
            await unitOfWork.SaveChangesAsync();
            return ServiceResult<bool>.Success(true);
        }
    }
}
