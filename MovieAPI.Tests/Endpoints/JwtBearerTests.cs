using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using Authentication.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace MovieAPI.Tests.Endpoints;

[Trait("Priority", "Critical")]
[Trait("TestType", "HTTP")]
public class JwtBearerTests : IAsyncLifetime
{
    private const string Issuer = "TestIssuer";
    private const string Audience = "TestApi";
    private readonly byte[] key = RandomNumberGenerator.GetBytes(64);
    private readonly WebApplication app;

    public JwtBearerTests()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        var settings = builder.Configuration.GetSection("JwtSettings");
        settings["Issuer"] = Issuer;
        settings["Audience"] = Audience;
        settings["Secret"] = Convert.ToBase64String(key);
        builder.Services.AddJwtAuthentication(settings);
        builder.Services.AddAuthorization();

        app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        // These routes exercise the library without the movie database or a login endpoint.
        app.MapGet("/public", () => "public");
        app.MapGet("/me", (ClaimsPrincipal user) => user.Identity!.Name).RequireAuthorization();
        app.MapGet("/admin", () => "admin").RequireAuthorization(policy => policy.RequireRole("Admin"));
    }

    public Task InitializeAsync() => app.StartAsync();
    public Task DisposeAsync() => app.DisposeAsync().AsTask();

    [Fact]
    public async Task VerifiedClaimsBelongOnlyToTheCurrentRequest()
    {
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token());
        Assert.Equal("Marju", await client.GetStringAsync("/me"));
        Assert.Equal("admin", await client.GetStringAsync("/admin"));

        client.DefaultRequestHeaders.Authorization = null;
        using var response = await client.GetAsync("/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        Assert.Equal("public", await client.GetStringAsync("/public"));
    }

    [Fact]
    public async Task AValidIdentityWithoutTheRequiredRoleIsForbidden()
    {
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(role: "Reader"));
        Assert.Equal("Marju", await client.GetStringAsync("/me"));
        using var response = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("wrong key")]
    [InlineData("wrong issuer")]
    [InlineData("wrong audience")]
    [InlineData("audience trailing slash")]
    [InlineData("expired")]
    [InlineData("not yet valid")]
    [InlineData("no expiration")]
    [InlineData("wrong algorithm")]
    [InlineData("unsigned")]
    [InlineData("malformed")]
    public async Task InvalidTokensCannotAccessProtectedRoutes(string reason)
    {
        var token = reason switch
        {
            "wrong key" => Token(signingKey: RandomNumberGenerator.GetBytes(64)),
            "wrong issuer" => Token(issuer: "AnotherIssuer"),
            "wrong audience" => Token(audience: "AnotherApi"),
            "audience trailing slash" => Token(audience: Audience + "/"),
            "expired" => Token(minutesToExpiry: -1),
            "not yet valid" => Token(notBefore: DateTime.UtcNow.AddMinutes(1)),
            "no expiration" => Token(minutesToExpiry: null),
            "wrong algorithm" => Token(algorithm: SecurityAlgorithms.HmacSha384),
            "unsigned" => Token(algorithm: null),
            "malformed" => "invalid-token",
            _ => throw new ArgumentOutOfRangeException(nameof(reason))
        };
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.GetAsync("/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
    }

    private string Token(string issuer = Issuer, string audience = Audience, string role = "Admin",
        byte[]? signingKey = null, string? algorithm = SecurityAlgorithms.HmacSha256,
        int? minutesToExpiry = 30, DateTime? notBefore = null)
    {
        var credentials = algorithm is null ? null :
            new SigningCredentials(new SymmetricSecurityKey(signingKey ?? key), algorithm);
        var token = new JwtSecurityToken(issuer, audience,
            [new Claim(ClaimTypes.Name, "Marju"), new Claim(ClaimTypes.Role, role)],
            notBefore, minutesToExpiry is int minutes ? DateTime.UtcNow.AddMinutes(minutes) : null, credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
