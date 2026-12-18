using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MovieAPI.Presentation.Responses;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Demonstrates authenticated access without any role requirement.</summary>
[ApiController]
[ApiVersion("2.0")]
[Route("api/securedata")]
public sealed class SecureDataController : ControllerBase
{
    /// <summary>Greet the user identified by the validated bearer token.</summary>
    /// <response code="200">A personalized greeting.</response>
    /// <response code="401">A valid bearer token is required.</response>
    [Authorize]
    [HttpGet]
    [ProducesResponseType<SecureDataResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<SecureDataResponse> Get() =>
        Ok(new SecureDataResponse($"Grattis {User.Identity!.Name}, du har nått en skyddad endpoint!"));
}
