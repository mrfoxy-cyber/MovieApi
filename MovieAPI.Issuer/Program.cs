using Authentication.Configuration;
using Authentication.Login;

namespace MovieAPI.Issuer;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddRotatingJwtIssuer<LabVerifier>(
            builder.Configuration.GetSection("JwtSettings"), builder.Configuration.GetSection("Rotation"));
        var app = builder.Build();
        app.MapSigningKeys();
        if (app.Environment.IsDevelopment())
        {
            app.MapPost("/api/auth/login", async (Credentials input, IJwtLogin login, HttpContext http) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                if (!http.Request.IsHttps || string.IsNullOrWhiteSpace(input.Username) || string.IsNullOrWhiteSpace(input.Password))
                    return Results.BadRequest();
                var token = await login.AuthenticateAsync(input.Username, input.Password, http.RequestAborted);
                return token is null ? Results.Unauthorized() : Results.Ok(new { token });
            });
        }
        app.Run();
    }

    private sealed class Credentials
    {
        public string? Username { get; init; }
        public string? Password { get; init; }
    }

    private sealed class LabVerifier(IHostEnvironment environment) : ICredentialVerifier
    {
        public Task<VerifiedIdentity?> VerifyAsync(string username, string password, CancellationToken cancellationToken) =>
            Task.FromResult<VerifiedIdentity?>(environment.IsDevelopment() && username == "admin" && password == "hemligt"
                ? new VerifiedIdentity("demo:1", "admin") : null);
    }
}
