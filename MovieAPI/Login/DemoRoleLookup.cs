using Authentication.Authorization;

namespace MovieAPI.Login;

internal sealed class DemoRoleLookup(IHostEnvironment environment) : IRoleLookup
{
    public Task<IReadOnlyCollection<string>> GetRolesAsync(string subject, CancellationToken cancellationToken)
    {
        IReadOnlyCollection<string> roles = environment.IsDevelopment() && subject == DemoCredentialVerifier.AccountId
            ? ["Admin"]
            : [];
        return Task.FromResult(roles);
    }
}
