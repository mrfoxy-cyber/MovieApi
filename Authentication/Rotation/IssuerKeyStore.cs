using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace Authentication.Rotation;

internal sealed record RetiredKey(PublicKey Key, DateTimeOffset Until);
internal sealed record IssuerState(byte[] ActivePkcs8, RetiredKey[] Retired);

/// <summary>Optional local persistence for one issuer process. The state file never contains plaintext key bytes.</summary>
internal sealed class IssuerKeyStore : IDisposable
{
    private readonly string path;
    private readonly IDataProtector protector;
    private readonly FileStream ownership;

    public IssuerKeyStore(string path, IDataProtectionProvider provider, string issuer, string audience)
    {
        if (!Path.IsPathFullyQualified(path))
            throw new InvalidOperationException("Rotation:StatePath must be an absolute file path.");
        this.path = path;
        protector = provider.CreateProtector("Authentication.Rotation.v1", issuer, audience);
        // The operator provides a private directory. Refuse concurrent owners of this file.
        ownership = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    public IssuerState? Load()
    {
        byte[] ciphertext;
        try { ciphertext = File.ReadAllBytes(path); }
        catch (FileNotFoundException) { return null; }
        var plaintext = protector.Unprotect(ciphertext);
        try
        {
            return JsonSerializer.Deserialize<IssuerState>(plaintext)
                ?? throw new InvalidDataException("Invalid issuer key state.");
        }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    public void Save(RSA active, RetiredKey[] retired)
    {
        var privateKey = active.ExportPkcs8PrivateKey();
        try
        {
            var plaintext = JsonSerializer.SerializeToUtf8Bytes(new IssuerState(privateKey, retired));
            try
            {
                var encrypted = protector.Protect(plaintext);
                var temporary = path + ".tmp";
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(encrypted);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temporary, path, overwrite: true);
            }
            finally { CryptographicOperations.ZeroMemory(plaintext); }
        }
        finally { CryptographicOperations.ZeroMemory(privateKey); }
    }

    public void Dispose() => ownership.Dispose();
}
