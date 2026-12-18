namespace Authentication.Login;

/// <summary>Only facts established by the host's credential check belong here.</summary>
public sealed record VerifiedIdentity(string Subject, string Name);

public interface ICredentialVerifier
{
    /// <summary>Return the account snapshot on success or null for invalid credentials.</summary>
    Task<VerifiedIdentity?> VerifyAsync(string username, string password, CancellationToken cancellationToken);
}
