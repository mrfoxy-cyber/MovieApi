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
        return services.AddBearer<JwtSettings>(settings => settings, (parameters, settings) =>
        {
            parameters.ValidAlgorithms = [SecurityAlgorithms.HmacSha256];
            parameters.IssuerSigningKey = settings.SigningKey;
        });
    }

    internal static IServiceCollection AddBearer<T>(this IServiceCollection services, Func<T, JwtTarget> target,
        Action<TokenValidationParameters, T> configureKeys) where T : class
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<T>((options, source) =>
            {
                var settings = target(source);
                options.IncludeErrorDetails = false;
                options.SaveToken = false;
                // Map the JWT subject (sub) to ClaimTypes.NameIdentifier.
                options.MapInboundClaims = true;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    RequireSignedTokens = true,
                    ValidateIssuerSigningKey = true,

                    ValidateIssuer = true,
                    ValidIssuer = settings.Issuer,
                    ValidateAudience = true,
                    ValidAudience = settings.Audience,
                    IgnoreTrailingSlashWhenValidatingAudience = false,

                    RequireExpirationTime = true,
                    ValidateLifetime = true,
                    // Separate hosts must synchronize their clocks.
                    ClockSkew = TimeSpan.Zero
                };
                configureKeys(options.TokenValidationParameters, source);
            });

        return services;
    }

    /// <summary>Enable login in hosts that issue their own lab tokens.</summary>
    public static IServiceCollection AddJwtLogin<TVerifier>(this IServiceCollection services)
        where TVerifier : class, ICredentialVerifier
    {
        services.AddSingleton<IssueToken>(sp =>
        {
            var settings = sp.GetRequiredService<JwtSettings>();
            var clock = sp.GetRequiredService<TimeProvider>();
            var credentials = new SigningCredentials(settings.SigningKey, SecurityAlgorithms.HmacSha256);
            return identity => JwtToken.Write(identity, settings, credentials, clock.GetUtcNow());
        });
        return services.AddLogin<TVerifier>();
    }

    internal static IServiceCollection AddLogin<TVerifier>(this IServiceCollection services)
        where TVerifier : class, ICredentialVerifier
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ICredentialVerifier, TVerifier>();
        services.AddScoped<IJwtLogin, JwtLogin>();
        return services;
    }
}
