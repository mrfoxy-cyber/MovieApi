using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Authentication.Login;
using Authentication.Rotation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace Authentication.Configuration;

public static class RotationRegistration
{
    private static void ValidateInstance(string name, string? credential)
    {
        if (name.Length is < 1 or > 64 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new InvalidOperationException("Use an alphanumeric instance ID with optional hyphens or underscores.");
        Span<byte> bytes = stackalloc byte[32];
        if (credential is null || !Convert.TryFromBase64String(credential, bytes, out var length) ||
            length != 32 || credential != Convert.ToBase64String(bytes))
            throw new InvalidOperationException("Each instance credential must be 32 random bytes encoded as Base64.");
    }

    public static IServiceCollection AddRotatingJwtIssuer<TVerifier>(this IServiceCollection services,
        IConfigurationSection jwt, IConfigurationSection rotation) where TVerifier : class, ICredentialVerifier
    {
        var instances = rotation.GetSection("Instances").GetChildren()
            .ToDictionary(c => c.Key, c => c.Value!, StringComparer.Ordinal);
        if (instances.Count == 0 || instances.Values.Distinct().Count() != instances.Count)
            throw new InvalidOperationException("Configure a distinct Rotation:Instances credential per API.");
        foreach (var (name, credential) in instances) ValidateInstance(name, credential);
        var interval = rotation.GetValue("IntervalSeconds", 86400);
        if (interval < 30) throw new InvalidOperationException("Rotation interval must be at least 30 seconds.");

        var target = new JwtTarget(jwt);
        services.AddSingleton(target);
        var path = rotation["StatePath"];
        if (!string.IsNullOrWhiteSpace(path))
        {
            services.AddDataProtection();
            services.AddSingleton(sp => new IssuerKeyStore(path, sp.GetRequiredService<IDataProtectionProvider>(),
                target.Issuer, target.Audience));
        }
        services.AddSingleton(new InstanceCredentials(instances));
        services.AddSingleton<KeyRotation>();
        services.AddSingleton<IssueToken>(sp => sp.GetRequiredService<KeyRotation>().Sign);
        services.AddHostedService(sp => new RotationWorker(sp.GetRequiredService<KeyRotation>(),
            TimeSpan.FromSeconds(interval), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<RotationWorker>>()));
        return services.AddLogin<TVerifier>();
    }

    private sealed class InstanceCredentials(Dictionary<string, string> tokens)
    {
        public bool Accepts(string name, string? header) =>
            tokens.TryGetValue(name, out var expected) &&
            AuthenticationHeaderValue.TryParse(header, out var parsed) &&
            parsed.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) && parsed.Parameter is { } actual &&
            CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual));
    }

    public static void MapSigningKeys(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/.well-known/jwks.json", (HttpContext http, KeyRotation keys) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(keys.Published());
        });
        endpoints.MapPost("/rotation/ack/{instance}", (string instance, Receipt receipt, HttpContext http,
            InstanceCredentials credentials, KeyRotation keys) =>
        {
            if (!http.Request.IsHttps || !credentials.Accepts(instance, http.Request.Headers.Authorization))
                return Results.Unauthorized();
            return keys.Acknowledge(instance, receipt) ? Results.NoContent() : Results.Conflict();
        });
    }

    public static IServiceCollection AddRemoteJwtValidation(this IServiceCollection services, IConfigurationSection jwt)
    {
        var target = new JwtTarget(jwt);
        if (!Uri.TryCreate(target.Issuer, UriKind.Absolute, out var issuer) || issuer.Scheme != Uri.UriSchemeHttps ||
            issuer.UserInfo != "" || issuer.Query != "" || issuer.Fragment != "" || issuer.AbsolutePath != "/")
            throw new InvalidOperationException("Remote JWT issuer must be an HTTPS origin.");
        var instance = JwtTarget.Required(jwt, "InstanceId");
        var secret = JwtTarget.Required(jwt, "InstanceSecret");
        ValidateInstance(instance, secret);
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpClient(KeySynchronization.ClientName, client =>
        {
            client.BaseAddress = issuer;
            client.Timeout = TimeSpan.FromSeconds(5);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddSingleton(sp => new KeySynchronization(target, instance, secret,
            sp.GetRequiredService<IHttpClientFactory>(), sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<KeySynchronization>>()));
        services.AddHostedService(sp => sp.GetRequiredService<KeySynchronization>());
        return services.AddBearer<KeySynchronization>(sync => sync.Target, (parameters, sync) =>
        {
            parameters.ValidAlgorithms = [SecurityAlgorithms.RsaSha256];
            parameters.TryAllIssuerSigningKeys = false;
            parameters.IssuerSigningKeyResolver = (_, _, kid, _) => sync.Resolve(kid);
        });
    }

    public static void MapSigningKeyReadiness(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/health/keys", (KeySynchronization sync) =>
            sync.IsReady ? Results.Ok() : Results.StatusCode(StatusCodes.Status503ServiceUnavailable))
            .ExcludeFromDescription();
}
