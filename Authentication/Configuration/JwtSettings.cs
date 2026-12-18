using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace Authentication.Configuration;

internal class JwtTarget
{
    public string Issuer { get; }
    public string Audience { get; }

    public JwtTarget(IConfigurationSection section)
    {
        Issuer = Required(section, nameof(Issuer));
        Audience = Required(section, nameof(Audience));
    }

    internal static string Required(IConfigurationSection section, string name) =>
        string.IsNullOrWhiteSpace(section[name])
            ? throw new InvalidOperationException($"{section.Path}:{name} is required.")
            : section[name]!;
}

internal sealed class JwtSettings : JwtTarget
{
    public SymmetricSecurityKey SigningKey { get; }

    public JwtSettings(IConfigurationSection section) : base(section)
    {
        var secret = Required(section, "Secret");

        byte[] key;
        try
        {
            key = Convert.FromBase64String(secret);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"{section.Path}:Secret must be valid Base64.");
        }

        if (key.Length < 32)
            throw new InvalidOperationException($"{section.Path}:Secret must decode to at least 32 bytes for HS256.");

        SigningKey = new SymmetricSecurityKey(key);
    }
}
