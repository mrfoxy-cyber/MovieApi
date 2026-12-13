using MovieAPI.Contracts.Services;

using MovieAPI.Core.DomainContracts;

namespace MovieAPI.Services
{
    public class ServiceManager : IServiceManager
    {
        public IActorService Actors { get; }
        public IMovieService Movies { get; }
        public IReviewService Reviews { get; }
        public IGenreService Genres { get; }
        public IPersonService Persons { get; }

        public static ServiceManager Create(IUnitOfwork work)
        {
            var persons = ServiceInterceptor<IPersonService>.Wrap(new PersonService(work), work);
            return new ServiceManager(
                ServiceInterceptor<IActorService>.Wrap(new ActorService(work, persons), work),
                ServiceInterceptor<IMovieService>.Wrap(new MovieService(work), work),
                ServiceInterceptor<IReviewService>.Wrap(new ReviewService(work), work),
                ServiceInterceptor<IGenreService>.Wrap(new GenreService(work), work),
                persons);
        }

        public ServiceManager(IActorService actors, IMovieService movies,
            IReviewService reviews, IGenreService genres, IPersonService persons)
        {
            Actors = actors;
            Movies = movies;
            Reviews = reviews;
            Genres = genres;
            Persons = persons;
        }
    }
}
