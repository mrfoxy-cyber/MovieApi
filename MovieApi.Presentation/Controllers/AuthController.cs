using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Services;
using MovieAPI.Presentation.Responses;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Development login for the JWT lab.</summary>
[ApiController]
[ApiVersion("2.0")]
[Route("api/auth")]
public sealed class AuthController(AuthenticateUser authenticate) : ControllerBase
{
    /// <summary>Exchange valid demo credentials for a 30-minute bearer token.</summary>
    /// <response code="200">A signed identity token.</response>
    /// <response code="400">A username and password are required.</response>
    /// <response code="401">The credentials were rejected.</response>
    /// <response code="415">The request body must be JSON.</response>
    [AllowAnonymous]
    [HttpPost("login")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var token = await authenticate(request.Username, request.Password, cancellationToken);
        if (token is null) return Unauthorized();
        return Ok(new LoginResponse { Token = token });
    }
}
