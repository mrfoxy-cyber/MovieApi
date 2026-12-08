using System;
using System.Collections.Generic;
using System.Text;

namespace MovieAPI.Contracts.Services
{
    public interface IServiceManager
    {
        IActorService Actors { get; }
    }
}
