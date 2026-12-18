using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Authentication.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace Authentication.Login;

public interface IJwtLogin
{
    Task<string?> AuthenticateAsync(string username, string password, CancellationToken cancellationToken);
}

internal sealed class JwtLogin(ICredentialVerifier verifier, JwtSettings settings, TimeProvider clock) : IJwtLogin
{
    public async Task<string?> AuthenticateAsync(string username, string password, CancellationToken cancellationToken)
    {
        var identity = await verifier.VerifyAsync(username, password, cancellationToken);
        if (identity is null) return null;

        return IssueToken(identity);
    }

    private string IssueToken(VerifiedIdentity identity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identity.Subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(identity.Name);

        var now = clock.GetUtcNow().UtcDateTime;
        var token = new JwtSecurityToken(
            issuer: settings.Issuer,
            audience: settings.Audience,
            claims: [
                new Claim(JwtRegisteredClaimNames.Sub, identity.Subject),
                new Claim(ClaimTypes.Name, identity.Name)
            ],
            notBefore: now,
            expires: now.AddMinutes(30),
            signingCredentials: new SigningCredentials(settings.SigningKey, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
