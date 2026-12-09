using Microsoft.AspNetCore.Mvc;
using MovieAPI.Core.ServiceResults;

namespace MovieAPI.Presentation.Controllers;

public abstract class ServiceControllerBase : ControllerBase
{
    protected ActionResult ToErrorResult<T>(ServiceResult<T> result)
    {
        if (result.Error == ServiceError.Validation)
        {
            ModelState.AddModelError(result.Field ?? string.Empty, result.Message!);
            return ValidationProblem(ModelState);
        }

        return result.Error switch
        {
            ServiceError.NotFound => Problem(statusCode: 404, title: "Resource not found", detail: result.Message),
            ServiceError.Conflict => Problem(statusCode: 409, title: "Request conflicts with existing data", detail: result.Message),
            _ => throw new InvalidOperationException("Expected a service error result.")
        };
    }
}
