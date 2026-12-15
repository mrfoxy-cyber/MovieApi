using Microsoft.AspNetCore.Mvc;
using MovieAPI.Core.ServiceResults;

using MovieAPI.Core.Errors;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Converts service errors into consistent HTTP responses.</summary>
public abstract class ServiceControllerBase : ControllerBase
{
    /// <summary>Maps a failed service result to an HTTP error.</summary>
    /// <typeparam name="T">The type of value the service returns on success.</typeparam>
    /// <param name="result">The failed service result.</param>
    /// <returns>A validation problem (400), a missing resource (404) or a conflict (409).</returns>
    protected ActionResult ToErrorResult<T>(ServiceResult<T> result)
    {
        if (result.Error == ServiceError.Validation)
        {
            ModelState.AddModelError(result.Field ?? string.Empty, result.Message!);
            return ValidationProblem(ModelState);
        }

        return result.Error switch
        {
            ServiceError.NotFound => Problem(statusCode: 404, title: ErrorMessages.ResourceNotFoundTitle, detail: result.Message),
            ServiceError.Conflict => Problem(statusCode: 409, title: ErrorMessages.ConflictTitle, detail: result.Message),
            _ => throw new InvalidOperationException(ErrorMessages.ExpectedServiceErrorResult)
        };
    }
}
