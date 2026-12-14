using Microsoft.AspNetCore.Mvc;
using MovieAPI.Core.ServiceResults;

using MovieAPI.Core.Errors;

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
            ServiceError.NotFound => Problem(statusCode: 404, title: ErrorMessages.ResourceNotFoundTitle, detail: result.Message),
            ServiceError.Conflict => Problem(statusCode: 409, title: ErrorMessages.ConflictTitle, detail: result.Message),
            _ => throw new InvalidOperationException(ErrorMessages.ExpectedServiceErrorResult)
        };
    }
}
