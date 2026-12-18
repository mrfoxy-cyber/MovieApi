using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Authentication.Configuration;
using Authentication.Login;
using Authentication.Rotation;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using MovieAPI.Presentation.Responses;
using Xunit;
using IssuerHost = Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<MovieAPI.Issuer.Program>;

namespace MovieAPI.Tests.Endpoints;

[Trait("Priority", "Critical")]
[Trait("TestType", "HTTP")]
public class KeyRotationTests
{
    private const string Origin = "https://issuer.test";
    private readonly Dictionary<string, string> credentials = new[] { "a", "b", "c" }
        .ToDictionary(name => name, _ => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
    private readonly TestClock clock = new();

    private sealed class TestClock : TimeProvider
    {
        private readonly DateTimeOffset initial = DateTimeOffset.UtcNow.AddSeconds(-1);
        public TimeSpan Elapsed { get; set; }
        public override DateTimeOffset GetUtcNow() => initial + Elapsed;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Elapsed.Ticks;
    }

    // Drive the real workers' synchronization methods manually so no test waits for a timer.
    private IssuerHost Issuer() => new IssuerHost().WithWebHostBuilder(builder =>
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("JwtSettings:Issuer", Origin);
        builder.UseSetting("Rotation:StatePath", "");
        foreach (var (name, token) in credentials) builder.UseSetting($"Rotation:Instances:{name}", token);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IHostedService>();
            services.AddSingleton<TimeProvider>(clock);
        });
    });

    private WebApplicationFactory<Program> Api(IssuerHost issuer, string name, string? secret = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("JwtSettings:Mode", "Remote");
            builder.UseSetting("JwtSettings:Issuer", Origin);
            builder.UseSetting("JwtSettings:InstanceId", name);
            builder.UseSetting("JwtSettings:InstanceSecret", secret ?? credentials[name]);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddSingleton<TimeProvider>(clock);
                services.AddHttpClient(KeySynchronization.ClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => issuer.Server.CreateHandler());
            });
        });

    private static async Task<string> Login(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/login", new { username = "admin", password = "hemligt" });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!.Token;
    }

    private static async Task Check(HttpClient client, string path, HttpStatusCode expected, string? token = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request);
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task ThreeInstancesInstallPublicKeysBeforeCutoverAndAcceptBothGenerations()
    {
        await using var issuer = Issuer();
        using var login = issuer.CreateClient(new() { BaseAddress = new Uri(Origin) });
        var rotation = issuer.Services.GetRequiredService<KeyRotation>();
        await using var a = Api(issuer, "a");
        await using var b = Api(issuer, "b");
        await using var c = Api(issuer, "c");
        var hosts = new[] { a, b, c };
        var replicas = hosts.Select(host => host.Services.GetRequiredService<KeySynchronization>()).ToArray();
        using var api = a.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        Assert.Null(a.Services.GetService<IJwtLogin>());
        await Check(api, "/health/keys", HttpStatusCode.ServiceUnavailable);
        using var absent = await api.PostAsJsonAsync("/api/auth/login", new { });
        Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
        var old = await Login(login);
        await Check(api, "/api/securedata", HttpStatusCode.Unauthorized, old);
        foreach (var replica in replicas) await replica.RefreshAsync(default);
        await Check(api, "/health/keys", HttpStatusCode.OK);
        await Check(api, "/api/securedata", HttpStatusCode.OK, old);
        var first = rotation.Status().ActiveKid;
        Assert.True(rotation.Begin());
        Assert.False(rotation.Begin());
        var next = rotation.Status().PendingKid;
        Assert.NotNull(next);
        Assert.NotEqual(first, next);
        var jwks = await login.GetFromJsonAsync<JsonElement>("/.well-known/jwks.json");
        Assert.Equal(2, jwks.GetProperty("keys").GetArrayLength());
        foreach (var key in jwks.GetProperty("keys").EnumerateArray())
            Assert.Equal(new[] { "alg", "e", "kid", "kty", "n", "use" }, key.EnumerateObject().Select(p => p.Name).Order());

        await replicas[0].RefreshAsync(default);
        await replicas[0].RefreshAsync(default);
        Assert.Equal(new[] { "b", "c" }, rotation.Status().WaitingFor);
        await replicas[1].RefreshAsync(default);
        Assert.Equal("c", Assert.Single(rotation.Status().WaitingFor));
        var reader = new JwtSecurityTokenHandler();
        Assert.Equal(first, reader.ReadJwtToken(await Login(login)).Header.Kid);
        await replicas[2].RefreshAsync(default);
        var fresh = await Login(login);
        Assert.Equal(next, reader.ReadJwtToken(fresh).Header.Kid);
        Assert.Equal(SecurityAlgorithms.RsaSha256, reader.ReadJwtToken(fresh).Header.Alg);
        Assert.Null(rotation.Status().PendingKid);
        foreach (var host in hosts)
        {
            using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
            await Check(client, "/api/securedata", HttpStatusCode.OK, old);
            await Check(client, "/api/securedata", HttpStatusCode.OK, fresh);
        }

        clock.Elapsed = TimeSpan.FromMinutes(30) - TimeSpan.FromTicks(1);
        Assert.Equal(2, rotation.Published().Keys.Length);
        clock.Elapsed = TimeSpan.FromMinutes(30);
        await replicas[0].RefreshAsync(default);
        Assert.Empty(replicas[0].Resolve(first));
        Assert.Equal(next, Assert.Single(rotation.Published().Keys).Kid);
        Assert.Empty(replicas[0].Resolve(null));
        Assert.Empty(replicas[0].Resolve("unknown"));
    }

    [Fact]
    public async Task RemoteApiRejectsSharedKeyTokensEvenWhenTheKeyIdMatches()
    {
        await using var issuer = Issuer();
        await using var host = Api(issuer, "a");
        using var api = host.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        await host.Services.GetRequiredService<KeySynchronization>().RefreshAsync(default);
        var key = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32))
        {
            KeyId = issuer.Services.GetRequiredService<KeyRotation>().Status().ActiveKid
        };
        var local = new JwtSecurityToken(Origin, "MovieAPI", expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        await Check(api, "/api/securedata", HttpStatusCode.Unauthorized, new JwtSecurityTokenHandler().WriteToken(local));
    }

    [Fact]
    public async Task ExpiredReplicaStopsServingBeforeItLeavesTheFrontierAndMustRejoin()
    {
        await using var issuer = Issuer();
        await using var a = Api(issuer, "a");
        await using var b = Api(issuer, "b");
        var rotation = issuer.Services.GetRequiredService<KeyRotation>();
        var online = a.Services.GetRequiredService<KeySynchronization>();
        var offline = b.Services.GetRequiredService<KeySynchronization>();
        using var login = issuer.CreateClient(new() { BaseAddress = new Uri(Origin) });
        using var api = b.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var old = await Login(login);
        await online.RefreshAsync(default);
        await offline.RefreshAsync(default);
        Assert.True(rotation.Begin());
        var next = rotation.Status().PendingKid;
        clock.Elapsed = TimeSpan.FromSeconds(30);
        await online.RefreshAsync(default);
        Assert.False(offline.IsReady);
        await Check(api, "/health/keys", HttpStatusCode.ServiceUnavailable);
        await Check(api, "/api/securedata", HttpStatusCode.Unauthorized, old);
        Assert.Equal("b", Assert.Single(rotation.Status().WaitingFor));
        clock.Elapsed = TimeSpan.FromSeconds(45);
        Assert.Equal(next, rotation.Status().ActiveKid);
        Assert.Empty(offline.Resolve(next));
        await offline.RefreshAsync(default);
        Assert.True(offline.IsReady);
        Assert.Single(offline.Resolve(next));
        await Check(api, "/api/securedata", HttpStatusCode.OK, old);
        Assert.Equal(2, rotation.Status().Members);
    }

    [Fact]
    public async Task EmptyFrontierWithoutLiveMembersDoesNotActivateTheNextKey()
    {
        await using var issuer = Issuer();
        await using var host = Api(issuer, "a");
        var rotation = issuer.Services.GetRequiredService<KeyRotation>();
        var replica = host.Services.GetRequiredService<KeySynchronization>();
        await replica.RefreshAsync(default);
        var first = rotation.Status().ActiveKid;
        Assert.True(rotation.Begin());
        var candidate = rotation.Status().PendingKid;
        Assert.NotNull(candidate);

        // The last member disappears before installing the candidate.
        clock.Elapsed = KeyRotation.MembershipLease;
        var empty = rotation.Status();
        Assert.Empty(empty.WaitingFor);
        Assert.Equal(0, empty.Members);
        Assert.Equal(first, empty.ActiveKid);
        Assert.Equal(candidate, empty.PendingKid);

        await replica.RefreshAsync(default);
        var rejoined = rotation.Status();
        Assert.Empty(rejoined.WaitingFor);
        Assert.Equal(1, rejoined.Members);
        Assert.Equal(candidate, rejoined.ActiveKid);
        Assert.Null(rejoined.PendingKid);
    }

    [Fact]
    public async Task InvalidCredentialsAndStaleOrPartialReceiptsCannotAdvanceTheFrontier()
    {
        await using var issuer = Issuer();
        using var client = issuer.CreateClient(new() { BaseAddress = new Uri(Origin) });
        await using var invalid = Api(issuer, "a", credentials["b"]);
        var sync = invalid.Services.GetRequiredService<KeySynchronization>();
        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => sync.RefreshAsync(default));
        Assert.Equal(HttpStatusCode.Unauthorized, failure.StatusCode);
        Assert.False(sync.IsReady);
        var rotation = issuer.Services.GetRequiredService<KeyRotation>();
        Assert.False(rotation.Begin());
        var session = Guid.NewGuid();
        var first = rotation.Status().ActiveKid;
        var receipt = new Receipt(session, [first]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", credentials["a"]);
        using var accepted = await client.PostAsJsonAsync("/rotation/ack/a", receipt);
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        Assert.True(rotation.Begin());
        using var stale = await client.PostAsJsonAsync("/rotation/ack/a", receipt);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.False(rotation.Acknowledge("a", new Receipt(session, [first, first])));
        // A replacement process with the same name cannot vouch for the previous one.
        Assert.True(rotation.Acknowledge("a", new Receipt(Guid.NewGuid(), [first, rotation.Status().PendingKid!])));
        Assert.Equal("a", Assert.Single(rotation.Status().WaitingFor));
        Assert.Equal(first, rotation.Status().ActiveKid);
    }

    [Fact]
    public void RestartRecoversTheSigningKeyAndOverlapButDoesNotTrustOldMembership()
    {
        var path = Path.Combine(Path.GetTempPath(), $"movie-issuer-{Guid.NewGuid():N}.bin");
        var provider = new EphemeralDataProtectionProvider();
        var section = new ConfigurationManager().GetSection("JwtSettings");
        section["Issuer"] = Origin;
        section["Audience"] = "MovieAPI";
        var target = new JwtTarget(section);
        IssuerKeyStore Open() => new(path, provider, target.Issuer, target.Audience);
        var identity = new VerifiedIdentity("42", "Marju");
        var session = Guid.NewGuid();
        string before, after;
        try
        {
            using (var store = Open())
            using (var original = new KeyRotation(target, clock, store))
            {
                before = original.Sign(identity);
                Assert.True(original.Acknowledge("a", new(session, [original.Status().ActiveKid])));
                Assert.True(original.Begin());
                Assert.True(original.Acknowledge("a", new(session, original.Published().Keys.Select(k => k.Kid).ToArray())));
                after = original.Sign(identity);
                Assert.True(original.Begin()); // Simulate exit before another switch.
            }

            using (var store = Open())
            using (var restored = new KeyRotation(target, clock, store))
            {
                Assert.Null(restored.Status().PendingKid);
                Assert.Equal(0, restored.Status().Members);
                var published = restored.Published().Keys;
                Assert.Equal(2, published.Length);
                var reader = new JwtSecurityTokenHandler();
                Assert.Equal(reader.ReadJwtToken(after).Header.Kid, restored.Status().ActiveKid);
                foreach (var token in new[] { before, after, restored.Sign(identity) })
                {
                    reader.ValidateToken(token, new TokenValidationParameters
                    {
                        ValidIssuer = Origin, ValidAudience = "MovieAPI", ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                        IssuerSigningKeys = published.Select(k => k.Import()), ValidateIssuerSigningKey = true
                    }, out _);
                }
                Assert.True(restored.Acknowledge("a", new(session, published.Select(k => k.Kid).ToArray())));
                Assert.False(restored.Begin());
            }

            // Corrupt state must fail closed instead of silently generating a replacement.
            File.WriteAllBytes(path, new byte[32]);
            using var broken = Open();
            Assert.ThrowsAny<CryptographicException>(() => broken.Load());
        }
        finally
        {
            File.Delete(path + ".lock");
            File.Delete(path + ".tmp");
            File.Delete(path);
        }
    }

    [Fact]
    public void RemoteRegistrationRequiresHttps()
    {
        var section = new ConfigurationManager().GetSection("JwtSettings");
        section["Issuer"] = "http://issuer.test";
        section["Audience"] = "MovieAPI";
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddRemoteJwtValidation(section));
    }
}
