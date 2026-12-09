using MovieAPI.Contracts.Services;

namespace MovieAPI.Services
{
    public class ServiceManager : IServiceManager
    {
        public IActorService Actors { get; }
        public IMovieService Movies { get; }
        public IReviewService Reviews { get; }
        public IGenreService Genres { get; }
        public IPersonService Persons { get; }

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
