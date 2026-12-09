using System;
using System.Collections.Generic;
using System.Text;

namespace MovieAPI.Core.DomainContracts
{
    public interface IUnitOfwork
    {
        IMovieRepository Movies { get; }
        IActorRepository Actors { get; }

        IReviewRepository Reviews { get; }

        IGenreRepository Genres { get; }
        IPersonRepository Persons { get; }
        Task<int> SaveChangesAsync();
    }
}
