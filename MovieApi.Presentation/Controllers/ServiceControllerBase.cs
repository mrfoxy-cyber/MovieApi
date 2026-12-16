using Microsoft.AspNetCore.Mvc;
using MovieAPI.Contracts.ServiceResults;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Converts service errors into consistent HTTP responses.</summary>
public abstract class ServiceControllerBase : ControllerBase
{
    protected ActionResult DeleteResponse(ServiceResult<bool> result) =>
        result.IsSuccess ? NoContent() : WriteError(result);

    // Keep the original empty 404 response on update and delete routes.
    protected ActionResult WriteError<T>(ServiceResult<T> result) =>
        result.Error == ServiceError.NotFound ? NotFound() : ToErrorResult(result);

    /// <summary>Maps a failed service result to an HTTP error.</summary>
    /// <typeparam name="T">The type of value the service returns on success.</typeparam>
    /// <param name="result">The failed service result.</param>
    /// <returns>A validation problem (400), a missing resource (404) or a conflict (409).</returns>
    protected ActionResult ToErrorResult<T>(ServiceResult<T> result)
    {
        if (result.Errors is { } errors)
        {
            if (result.Error == ServiceError.Conflict)
                return Problem(statusCode: 409, title: ApiMessages.ConflictTitle, detail: result.Message,
                    extensions: new Dictionary<string, object?> { ["errors"] = errors });

            foreach (var (field, messages) in errors)
                foreach (var message in messages)
                    ModelState.AddModelError(field, message);
            return ValidationProblem(ModelState);
        }

        if (result.Error == ServiceError.Validation)
        {
            ModelState.AddModelError(result.Field ?? string.Empty, result.Message!);
            return ValidationProblem(ModelState);
        }

        return result.Error switch
        {
            ServiceError.NotFound => Problem(statusCode: 404, title: ApiMessages.ResourceNotFoundTitle, detail: result.Message),
            ServiceError.Conflict => Problem(statusCode: 409, title: ApiMessages.ConflictTitle, detail: result.Message),
            _ => throw new InvalidOperationException(ApiMessages.ExpectedServiceErrorResult)
        };
    }
}
