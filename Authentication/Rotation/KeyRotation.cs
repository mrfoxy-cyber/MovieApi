using System.Security.Cryptography;
using Authentication.Configuration;
using Authentication.Login;
using Microsoft.IdentityModel.Tokens;

namespace Authentication.Rotation;

/// <summary>One signing authority. No network I/O occurs while holding the rotation lock.</summary>
internal sealed class KeyRotation : IDisposable
{
    // The validator stops serving before the issuer may drop it from the frontier.
    internal static readonly TimeSpan ServingLease = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan MembershipLease = TimeSpan.FromSeconds(45);

    private readonly object gate = new();
    private readonly Dictionary<(string Instance, Guid Session), long> members = [];
    private readonly HashSet<(string Instance, Guid Session)> frontier = [];
    private readonly List<RetiredKey> retired = [];
    private readonly JwtTarget target;
    private readonly TimeProvider clock;
    private readonly IssuerKeyStore? store;
    private readonly long? restoredAt;
    private SigningKey active;
    private SigningKey? next;

    public KeyRotation(JwtTarget target, TimeProvider clock, IssuerKeyStore? store = null)
    {
        this.target = target;
        this.clock = clock;
        this.store = store;
        var saved = store?.Load();
        if (saved is null)
        {
            active = new SigningKey();
            active.Persist(store, []);
            return;
        }

        try { active = new SigningKey(saved.ActivePkcs8); }
        finally { CryptographicOperations.ZeroMemory(saved.ActivePkcs8); }
        retired.AddRange(saved.Retired.Where(entry => entry.Until > clock.GetUtcNow()));
        // Pre-restart sessions must have rejoined or timed out before the next rotation.
        restoredAt = clock.GetTimestamp();
    }

    private sealed class SigningKey : IDisposable
    {
        private readonly RSA rsa = RSA.Create(2048);
        public PublicKey Public { get; }
        public SigningCredentials Credentials { get; }

        public SigningKey(byte[]? pkcs8 = null)
        {
            if (pkcs8 is not null) rsa.ImportPkcs8PrivateKey(pkcs8, out _);
            Public = PublicKey.Export(rsa);
            var key = new RsaSecurityKey(rsa) { KeyId = Public.Kid };
            Credentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256)
            {
                CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
            };
        }

        public void Persist(IssuerKeyStore? store, RetiredKey[] retired) => store?.Save(rsa, retired);
        public void Dispose() => rsa.Dispose();
    }

    public string Sign(VerifiedIdentity identity)
    {
        lock (gate)
            return JwtToken.Write(identity, target, active.Credentials, clock.GetUtcNow());
    }

    public PublicKeys Published()
    {
        lock (gate)
        {
            Prune();
            List<PublicKey> keys = [active.Public, .. retired.Select(entry => entry.Key)];
            if (next is not null) keys.Add(next.Public);
            return new([.. keys]);
        }
    }

    public bool Begin()
    {
        lock (gate)
        {
            Prune();
            if (next is not null || members.Count == 0) return false;
            if (restoredAt is long stamp && clock.GetElapsedTime(stamp) < MembershipLease) return false;
            next = new SigningKey();
            frontier.UnionWith(members.Keys);
            return true;
        }
    }

    public bool Acknowledge(string instance, Receipt receipt)
    {
        lock (gate)
        {
            var keys = Published().Keys;
            if (receipt.Session == Guid.Empty || receipt.Kids is null || receipt.Kids.Length != keys.Length ||
                !keys.Select(key => key.Kid).ToHashSet(StringComparer.Ordinal).SetEquals(receipt.Kids))
                return false;

            var member = (instance, receipt.Session);
            members[member] = clock.GetTimestamp();
            // A joining or returning session has already installed every published key.
            frontier.Remove(member);
            ActivateIfReady();
            return true;
        }
    }

    public RotationStatus Status()
    {
        lock (gate)
        {
            Prune();
            return new(active.Public.Kid, next?.Public.Kid, members.Count,
                frontier.Select(m => m.Instance).Order().ToArray(), retired.Count);
        }
    }

    private void Prune()
    {
        retired.RemoveAll(entry => entry.Until <= clock.GetUtcNow());
        var now = clock.GetTimestamp();
        foreach (var member in members.Where(m => clock.GetElapsedTime(m.Value, now) >= MembershipLease)
                     .Select(m => m.Key).ToArray())
        {
            members.Remove(member);
            frontier.Remove(member);
        }
        ActivateIfReady();
    }

    private void ActivateIfReady()
    {
        if (next is null || frontier.Count > 0 || members.Count == 0) return;
        // Sign() and this swap are serialized. Even a token issued just before the swap
        // has its entire lifetime covered. Only the old public key survives.
        var leaving = new RetiredKey(active.Public, clock.GetUtcNow() + JwtToken.Lifetime);
        // Commit first. A restart can abandon an unpublished candidate safely, but must
        // always recover the private key used by the most recently issued token.
        next.Persist(store, [.. retired, leaving]);
        retired.Add(leaving);
        active.Dispose();
        active = next;
        next = null;
    }

    public void Dispose()
    {
        lock (gate)
        {
            active.Dispose();
            next?.Dispose();
        }
    }
}

internal sealed record RotationStatus(string ActiveKid, string? PendingKid, int Members,
    string[] WaitingFor, int RetiredKeys);
