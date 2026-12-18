using Microsoft.AspNetCore.Mvc.ApplicationModels;
using MovieAPI.Presentation.Controllers;

namespace MovieAPI.Login;

// Remote validators have no credential verifier, login action or signing key.
internal sealed class ExternalLoginConvention : IApplicationModelConvention
{
    public void Apply(ApplicationModel application)
    {
        var login = application.Controllers.SingleOrDefault(c => c.ControllerType.AsType() == typeof(AuthController));
        if (login is not null) application.Controllers.Remove(login);
    }
}
