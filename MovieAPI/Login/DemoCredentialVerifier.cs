using Authentication.Login;

namespace MovieAPI.Login;

internal sealed class DemoCredentialVerifier(IHostEnvironment environment) : ICredentialVerifier
{
    internal const string AccountId = "demo:1";

    public Task<VerifiedIdentity?> VerifyAsync(string username, string password, CancellationToken cancellationToken)
    {
        // The instructor's sample account is only available in Development.
        VerifiedIdentity? identity = environment.IsDevelopment() && username == "admin" && password == "hemligt"
            ? new VerifiedIdentity(AccountId, "admin")
            : null;
        return Task.FromResult(identity);
    }
}
