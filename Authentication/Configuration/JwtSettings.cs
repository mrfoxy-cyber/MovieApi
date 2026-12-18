using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace Authentication.Configuration;

internal sealed class JwtSettings
{
    public string Issuer { get; }
    public string Audience { get; }
    public SymmetricSecurityKey SigningKey { get; }

    public JwtSettings(IConfigurationSection section)
    {
        Issuer = Required(nameof(Issuer));
        Audience = Required(nameof(Audience));
        var secret = Required("Secret");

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

        string Required(string name)
        {
            var value = section[name];
            if (string.IsNullOrWhiteSpace(value))
                throw new InvalidOperationException($"{section.Path}:{name} is required.");
            return value;
        }
    }
}
