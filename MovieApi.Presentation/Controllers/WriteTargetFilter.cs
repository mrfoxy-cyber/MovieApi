using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Services;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Give a missing route target precedence over field errors on a bound request.</summary>
/// <remarks>Valid requests use the service's normal lookup. MVC still handles malformed bodies and unsupported media types.</remarks>
internal sealed class WriteTargetFilter(IServiceManager services) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var args = context.ActionArguments;
        if (!context.ModelState.IsValid && args.TryGetValue("request", out var request) &&
            args.TryGetValue("id", out var key) && key is int id)
        {
            var exists = request switch
            {
                GenreUpdateDTO => await services.Genres.GetGenreByIdAsync(id) is not null,
                ActorUpdateDTO => await services.Actors.GetActorByIdAsync(id) is not null,
                PersonUpdateDTO => await services.Persons.GetPersonByIdAsync(id) is not null,
                _ => true
            };
            if (!exists)
            {
                context.Result = ((ControllerBase)context.Controller).Problem(statusCode: 404);
                return;
            }
        }
        await next();
    }
}
