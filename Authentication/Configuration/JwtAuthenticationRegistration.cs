using Authentication.Login;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

namespace Authentication.Configuration;

public static class JwtAuthenticationRegistration
{
    /// <summary>Register the default bearer handler using the host's validated JWT settings.</summary>
    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfigurationSection section)
    {
        services.AddJwtSettings(section);
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();

        // The handler looks up its options by scheme name. DI supplies the same key to the issuer.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<JwtSettings>((options, settings) =>
            {
                options.IncludeErrorDetails = false;
                options.SaveToken = false;
                // Map the JWT subject (sub) to ClaimTypes.NameIdentifier.
                options.MapInboundClaims = true;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    RequireSignedTokens = true,
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = settings.SigningKey,

                    ValidateIssuer = true,
                    ValidIssuer = settings.Issuer,
                    ValidateAudience = true,
                    ValidAudience = settings.Audience,
                    IgnoreTrailingSlashWhenValidatingAudience = false,

                    RequireExpirationTime = true,
                    ValidateLifetime = true,
                    // This lab issues and validates tokens on the same host.
                    ClockSkew = TimeSpan.Zero
                };
            });

        return services;
    }

    /// <summary>Enable login in hosts that issue their own lab tokens.</summary>
    public static IServiceCollection AddJwtLogin<TVerifier>(this IServiceCollection services)
        where TVerifier : class, ICredentialVerifier
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ICredentialVerifier, TVerifier>();
        services.AddScoped<IJwtLogin, JwtLogin>();
        return services;
    }
}
