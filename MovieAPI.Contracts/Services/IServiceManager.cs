using System;
using System.Collections.Generic;
using System.Text;

namespace MovieAPI.Contracts.Services
{
    public interface IServiceManager
    {
        IActorService Actors { get; }
        IMovieService Movies { get; }
        IReviewService Reviews { get; }
        IGenreService Genres { get; }
        IPersonService Persons { get; }
        IReportService Reports { get; }
    }
}
