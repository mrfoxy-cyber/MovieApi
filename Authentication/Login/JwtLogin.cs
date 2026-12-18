using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Authentication.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace Authentication.Login;

public interface IJwtLogin
{
    Task<string?> AuthenticateAsync(string username, string password, CancellationToken cancellationToken);
}

internal delegate string IssueToken(VerifiedIdentity identity);

internal sealed class JwtLogin(ICredentialVerifier verifier, IssueToken issue) : IJwtLogin
{
    public async Task<string?> AuthenticateAsync(string username, string password, CancellationToken cancellationToken)
    {
        var identity = await verifier.VerifyAsync(username, password, cancellationToken);
        if (identity is null) return null;

        return issue(identity);
    }
}

internal static class JwtToken
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    public static string Write(VerifiedIdentity identity, JwtTarget settings, SigningCredentials credentials,
        DateTimeOffset issuedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identity.Subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(identity.Name);

        var now = issuedAt.UtcDateTime;
        var token = new JwtSecurityToken(
            issuer: settings.Issuer,
            audience: settings.Audience,
            claims: [
                new Claim(JwtRegisteredClaimNames.Sub, identity.Subject),
                new Claim(ClaimTypes.Name, identity.Name)
            ],
            notBefore: now,
            expires: now.Add(Lifetime),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
