using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace Authentication.Rotation;

// Only these public fields cross the process boundary, using the JSON Web Key names.
internal sealed record PublicKeys(PublicKey[] Keys);
internal sealed record Receipt(Guid Session, string[] Kids);

internal sealed record PublicKey(string Kid, string Kty, string Use, string Alg, string N, string E)
{
    public static PublicKey Export(RSA key)
    {
        var parameters = key.ExportParameters(false);
        var kid = Base64UrlEncoder.Encode(new RsaSecurityKey(parameters).ComputeJwkThumbprint());
        return new(kid, "RSA", "sig", SecurityAlgorithms.RsaSha256,
            Base64UrlEncoder.Encode(parameters.Modulus!), Base64UrlEncoder.Encode(parameters.Exponent!));
    }

    public RsaSecurityKey Import()
    {
        if (Kty != "RSA" || Use != "sig" || Alg != SecurityAlgorithms.RsaSha256 ||
            string.IsNullOrEmpty(N) || string.IsNullOrEmpty(E))
            throw new InvalidDataException("Expected a public RS256 signing key.");

        using var rsa = RSA.Create();
        rsa.ImportParameters(new RSAParameters
        {
            Modulus = Base64UrlEncoder.DecodeBytes(N),
            Exponent = Base64UrlEncoder.DecodeBytes(E)
        });
        var key = new RsaSecurityKey(rsa.ExportParameters(false)) { KeyId = Kid };
        if (key.KeySize < 2048 || Base64UrlEncoder.Encode(key.ComputeJwkThumbprint()) != Kid)
            throw new InvalidDataException("The public key size or thumbprint is invalid.");
        return key;
    }

    public static bool Matches(RsaSecurityKey key, PublicKey candidate) =>
        candidate is { Kty: "RSA", Use: "sig", Alg: SecurityAlgorithms.RsaSha256 } &&
        candidate.N == Base64UrlEncoder.Encode(key.Parameters.Modulus!) &&
        candidate.E == Base64UrlEncoder.Encode(key.Parameters.Exponent!);
}
