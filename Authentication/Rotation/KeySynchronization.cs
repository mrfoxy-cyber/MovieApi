using System.Net.Http.Headers;
using System.Net.Http.Json;
using Authentication.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace Authentication.Rotation;

internal sealed class KeySynchronization(JwtTarget target, string instance, string credential,
    IHttpClientFactory clients, TimeProvider clock, ILogger<KeySynchronization> logger) : BackgroundService
{
    internal const string ClientName = "JwtKeyDistribution";
    private readonly Guid session = Guid.NewGuid();
    private sealed record Snapshot(Dictionary<string, RsaSecurityKey> Keys, long? ConfirmedAt);
    private volatile Snapshot current = new([], null);
    public JwtTarget Target => target;

    private bool Ready(Snapshot snapshot) => snapshot.ConfirmedAt is long stamp &&
        clock.GetElapsedTime(stamp) < KeyRotation.ServingLease;

    public bool IsReady => Ready(current);

    public IEnumerable<SecurityKey> Resolve(string? kid)
    {
        var snapshot = current;
        if (Ready(snapshot) && kid is not null && snapshot.Keys.TryGetValue(kid, out var key))
            return [key];
        return [];
    }

    internal async Task RefreshAsync(CancellationToken cancellationToken)
    {
        using var client = clients.CreateClient(ClientName);
        var set = await client.GetFromJsonAsync<PublicKeys>(".well-known/jwks.json", cancellationToken);
        if (set?.Keys is not { Length: > 0 } || set.Keys.Any(k => k is null))
            throw new InvalidDataException("Missing public signing keys.");

        var previous = current;
        var keys = set.Keys.ToDictionary(k => k.Kid, k =>
            previous.Keys.TryGetValue(k.Kid, out var cached) && PublicKey.Matches(cached, k) ? cached : k.Import(),
            StringComparer.Ordinal);
        // Install atomically BEFORE acknowledging. Until confirmation, retain only the
        // remaining time on an existing lease. New processes start with no lease.
        current = new(keys, previous.ConfirmedAt);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"rotation/ack/{instance}")
        {
            Content = JsonContent.Create(new Receipt(session, [.. keys.Keys]))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
        var started = clock.GetTimestamp();
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != System.Net.HttpStatusCode.NoContent)
            throw new InvalidDataException("Expected a key acknowledgement.");
        current = new(keys, started);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5), clock);
        do
        {
            try
            {
                await RefreshAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Key synchronization failed ({Error}). Ready: {Ready}. Retrying on the next poll.",
                    ex.GetType().Name, IsReady);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
