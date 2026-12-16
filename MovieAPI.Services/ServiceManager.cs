using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Services;

namespace MovieAPI.Services
{
    /// <summary>ServiceManager creates the services for one unit of work. The controller reaches MovieService through a ServiceInterceptor proxy.</summary>
    /// <remarks>The repositories share a change tracker and transaction, so the service can coordinate several edits with a single save.</remarks>
    public class ServiceManager : IServiceManager
    {
        public IActorService Actors { get; }
        public IMovieService Movies { get; }
        public IReviewService Reviews { get; }
        public IGenreService Genres { get; }
        public IPersonService Persons { get; }
        public IReportService Reports { get; }

        /// <summary>Wrap services that can write so every controller uses the same transaction and save policy.</summary>
        /// <remarks>ReportService only reads. It uses the same repository scope directly and avoids proxy dispatch on every report request.</remarks>
        public static ServiceManager Create(IUnitOfwork work, TimeProvider? clock = null)
        {
            return new ServiceManager(
                ServiceInterceptor<IActorService>.Wrap(w => new ActorService(w), work),
                ServiceInterceptor<IMovieService>.Wrap(w => new MovieService(w, clock ?? TimeProvider.System), work),
                ServiceInterceptor<IReviewService>.Wrap(w => new ReviewService(w), work),
                ServiceInterceptor<IGenreService>.Wrap(w => new GenreService(w), work),
                ServiceInterceptor<IPersonService>.Wrap(w => new PersonService(w), work),
                new ReportService(work));
        }

        public ServiceManager(IActorService actors, IMovieService movies,
            IReviewService reviews, IGenreService genres, IPersonService persons, IReportService reports)
        {
            Actors = actors;
            Movies = movies;
            Reviews = reviews;
            Genres = genres;
            Persons = persons;
            Reports = reports;
        }
    }
}
