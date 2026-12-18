using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Authentication.Configuration;

public static class JwtSettingsRegistration
{
    /// <summary>Validate once at startup so token issuance and validation share the same settings.</summary>
    public static IServiceCollection AddJwtSettings(this IServiceCollection services, IConfigurationSection section)
        => services.AddSingleton(new JwtSettings(section));
}
