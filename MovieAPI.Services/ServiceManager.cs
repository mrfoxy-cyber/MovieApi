using MovieAPI.Contracts.Services;

namespace MovieAPI.Services
{
    public class ServiceManager : IServiceManager
    {
        public IActorService Actors { get; }

        public ServiceManager(IActorService actors)
        {
            Actors = actors;
        }
    }
}
