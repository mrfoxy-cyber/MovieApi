using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using Authentication.Authorization;
using Authentication.Login;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using MovieAPI.BackgroundServices;
using MovieAPI.Presentation.Responses;
using Xunit;

namespace MovieAPI.Tests.Endpoints;

[Trait("Priority", "Critical")]
[Trait("TestType", "HTTP")]
public class LoginTests
{
    private static WebApplicationFactory<Program> CreateFactory(Action<IServiceCollection>? configure = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("JwtSettings:Secret", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
            builder.ConfigureServices(services =>
            {
                // These tests need neither development seeding nor the database worker.
                services.Remove(services.Single(s => s.ImplementationType == typeof(ReviewRefreshService)));
                configure?.Invoke(services);
            });
        });

    [Fact]
    public async Task LoginRejectsTheDemoAccountOutsideDevelopment()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var login = await client.PostAsJsonAsync("/api/auth/login", new { username = "admin", password = "hemligt" });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task LoginUsesOneVerifiedSnapshotAndOnlyRoleRequirementsLoadCurrentRoles()
    {
        var verifier = new TestVerifier();
        var roles = new TestRoles();
        await using var factory = CreateFactory(services =>
        {
            services.AddSingleton<ICredentialVerifier>(verifier);
            services.AddSingleton<IRoleLookup>(roles);
            services.AddControllers().AddApplicationPart(typeof(RoleProbeController).Assembly);
            services.AddAuthorization(options => options.AddPolicy("CanPublish",
                policy => policy.RequireClaim("permission", "publish")));
        });
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var anonymous = await client.GetAsync("/test/admin");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "alias", password = "test", sub = "fake", role = "Admin", permission = "publish"
        });
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<LoginResponse>())!.Token;
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        Assert.Equal("42", jwt.Subject);
        Assert.Equal("Marju", jwt.Claims.Single(c => c.Type == ClaimTypes.Name).Value);
        Assert.Equal(SecurityAlgorithms.HmacSha256, jwt.Header.Alg);
        Assert.Equal(TimeSpan.FromMinutes(30), jwt.ValidTo - jwt.ValidFrom);
        Assert.Equal(new[] { "aud", "exp", "iss", "nbf", "sub" }.Append(ClaimTypes.Name).Order(),
            jwt.Payload.Keys.Order());

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var greeting = await client.GetFromJsonAsync<SecureDataResponse>("/api/securedata");
        Assert.Contains("Marju", greeting!.Message);
        using var identityOnly = await client.GetAsync("/test/subject");
        Assert.Equal(HttpStatusCode.OK, identityOnly.StatusCode);
        Assert.Equal(0, roles.Calls);

        using var denied = await client.GetAsync("/test/admin");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(1, roles.Calls);
        roles.Current = ["Admin"];
        using var allowed = await client.GetAsync("/test/admin");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(2, roles.Calls);
        using var missingClaim = await client.GetAsync("/test/publish");
        Assert.Equal(HttpStatusCode.Forbidden, missingClaim.StatusCode);

        roles.Current = ["Admin", "Editor"];
        var before = roles.Calls;
        using var combined = await client.GetAsync("/test/edit");
        Assert.Equal(HttpStatusCode.OK, combined.StatusCode);
        Assert.Equal(before + 1, roles.Calls);
        roles.Current = ["Editor"];
        using var revoked = await client.GetAsync("/test/edit");
        Assert.Equal(HttpStatusCode.Forbidden, revoked.StatusCode);
        Assert.Equal(1, verifier.Calls);
    }

    private static AuthorizationHandlerContext AdminCheck(HttpContext? request) =>
        new([new RolesAuthorizationRequirement(["Admin"])],
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42")], "Test")),
            request);

    [Fact]
    public async Task MissingHttpContextFailsBeforeRoleLookup()
    {
        var roles = new TestRoles { Current = ["Admin"] };
        var context = AdminCheck(null);

        await new RoleAuthorizationHandler(roles).HandleAsync(context);

        Assert.True(context.HasFailed);
        Assert.Equal(0, roles.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RoleLookupReceivesTheRequestToken(bool canCancel)
    {
        using var source = new CancellationTokenSource();
        var token = canCancel ? source.Token : CancellationToken.None;
        var context = AdminCheck(new DefaultHttpContext { RequestAborted = token });
        var roles = new TestRoles { Current = ["Admin"] };

        await new RoleAuthorizationHandler(roles).HandleAsync(context);

        Assert.True(context.HasSucceeded);
        Assert.Equal(token, roles.RequestToken);
    }

    private sealed class TestVerifier : ICredentialVerifier
    {
        public int Calls { get; private set; }

        public Task<VerifiedIdentity?> VerifyAsync(string username, string password, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<VerifiedIdentity?>(username == "alias" && password == "test"
                ? new VerifiedIdentity("42", "Marju") : null);
        }
    }

    private sealed class TestRoles : IRoleLookup
    {
        public int Calls { get; private set; }
        public string[] Current { get; set; } = [];
        public CancellationToken RequestToken { get; private set; }

        public Task<IReadOnlyCollection<string>> GetRolesAsync(string subject, CancellationToken cancellationToken)
        {
            Assert.Equal("42", subject);
            RequestToken = cancellationToken;
            Calls++;
            return Task.FromResult<IReadOnlyCollection<string>>(Current);
        }
    }
}

// Only the test host discovers this controller.
[ApiController]
[Route("test")]
public sealed class RoleProbeController : ControllerBase
{
    [HttpGet("subject")]
    [Authorize(Policy = "HasUserId")]
    public IActionResult Subject() => Ok();

    [HttpGet("admin")]
    [Authorize(Roles = "Admin", Policy = "HasUserId")]
    public IActionResult Admin() => Ok();

    [HttpGet("publish")]
    [Authorize(Roles = "Admin", Policy = "CanPublish")]
    public IActionResult Publish() => Ok();

    [HttpGet("edit")]
    [Authorize(Roles = "Admin")]
    [Authorize(Roles = "Editor,Publisher")]
    public IActionResult Edit() => Ok();
}
