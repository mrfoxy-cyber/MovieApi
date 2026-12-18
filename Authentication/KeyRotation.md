# Rotating signing keys across MovieAPI instances

The [JWT assignment](../JWT-Assignment.md) still works with its original `https` profile. This extension separates the right to sign from the ability to verify. MovieAPI.Issuer owns the RSA private key. Each MovieAPI instance receives public keys and keeps authorization rules local.

## Run the four-process demo

From the repository root on Windows, use PowerShell 7.4+, .NET 10 and a trusted localhost HTTPS development certificate.

```powershell
dotnet dev-certs https --check --trust
dotnet build MovieAPI/MovieAPI.slnx
./tools/Test-KeyRotation.ps1
```

The [script](../tools/Test-KeyRotation.ps1) launches one issuer and three separate MovieAPI processes on temporary loopback ports. It generates per-process credentials in memory. The API processes run without Development seeding and with the review worker disabled. This test needs no movie database. It stops its own processes when finished.

The first output line reports the key ID accepted by A, B and C. After about 30 seconds the second line reports a different ID. The script checks the original token and a newly issued token against **each** API. It prints only public key IDs.

## What is the frontier?

At the start of rotation, the frontier contains every serving API process that still needs to install the new key. The issuer identifies a process by its configured instance ID and a fresh session ID generated at startup. A replacement process cannot acknowledge for an older process with the same name.

| Event | Waiting for | Issuer signs with | Published public keys |
| --- | --- | --- | --- |
| A, B and C have joined | Nobody | K1 | K1 |
| Publish K2 | A, B, C | K1 | K1, K2 |
| A confirms installation | B, C | K1 | K1, K2 |
| A repeats its receipt | B, C | K1 | K1, K2 |
| B confirms installation | C | K1 | K1, K2 |
| C confirms installation | Nobody | K2 | K1, K2 |
| 30 minutes after cutover | Nobody | K2 | K2 |

This example shows a single rotation. Faster rotations can leave several old public keys in circulation. Each has its own retirement time.

```mermaid
sequenceDiagram
    participant I as MovieAPI.Issuer
    participant A as API A
    participant B as API B
    participant C as API C
    Note over I: Publish K2 and keep signing with K1
    A->>I: GET /.well-known/jwks.json
    I-->>A: Public K1 and K2
    A->>A: Validate and install both
    A->>I: Authenticated receipt for K1 and K2
    Note over I: Waiting for B and C
    B->>I: Fetch, install and acknowledge
    Note over I: Waiting for C
    C->>I: Fetch, install and acknowledge
    Note over I: Switch to K2 and dispose of private K1
    Note over A,C: Both token generations work
    Note over I: Retire public K1 after 30 minutes
```

The runner is a [background service in each API](Rotation/KeySynchronization.cs). Every five seconds it pulls the issuer's [JSON Web Key Set](https://www.rfc-editor.org/rfc/rfc7517.html), validates the public RSA keys and their thumbprints, replaces the local snapshot, then posts the installed key IDs to `/rotation/ack/{instance}`. This works across separate machines with outbound HTTPS access to the issuer. No API needs a list of its peers or an inbound management endpoint.

The [issuer](Rotation/KeyRotation.cs) requires an exact match to the currently published set. An outdated receipt gets `409` and the API retries on its next poll. Duplicate receipts are harmless. The signing operation and key switch share a lock. A login therefore uses one complete key generation. Roles and passwords never travel with the public keys.

## How one request works

1. The client posts credentials to **the issuer**. [JwtLogin](Login/JwtLogin.cs) checks them once and passes the verified identity to the signing delegate.
2. The issuer returns a 30-minute RS256 token with a `kid` header. The ID is the public key's thumbprint.
3. The client sends the token to a protected MovieAPI route. MovieAPI looks up `kid` in its local snapshot. This lookup makes no network call. The token can select only a known key. It cannot choose where the API fetches keys.
4. The bearer handler verifies RS256, the signature, issuer, audience and lifetime. The existing authorization handler looks up roles only if the action requires them. A local HS256 token cannot be used in remote mode.

## What if C is offline?

The API starts unready. A successful receipt grants it a **30-second serving lease** measured from the start of its acknowledgement request. Polls renew that lease. The issuer keeps each process in membership for **45 seconds** after receiving its last valid receipt.

| Elapsed time since last confirmation | API C | Issuer |
| --- | --- | --- |
| Under 30 seconds | Continues verifying with installed keys | Waits for C if a new key is pending |
| 30 to 45 seconds | `GET /health/keys` returns `503`. Protected calls fail with `401`. | Still waits for C |
| 45 seconds or more | Remains unready | Drops C from the frontier. Allows cutover if another live member remains and all have acknowledged |
| After reconnection | Fetches and confirms the current set before serving again | Registers the session again |

Use `/health/keys` as a readiness probe in remote mode. Public movie routes retain their original access rules. If the issuer itself is unavailable for 30 seconds, protected access pauses across the fleet. This availability tradeoff prevents a disconnected process from serving indefinitely with an obsolete key set.

## Run the two projects manually

Use the [normal movie database setup](../README.md#run-locally) for this interactive version. The issuer needs no database. Choose one unique 32-byte random credential per deployed instance. This credential authenticates key receipts only. Keep it separate from the local lab's HS256 secret.

For the first local setup, run the following once. Running it again replaces the receipt credential for `movies` in both projects.

```powershell
$receipt = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
@{ 'Rotation:Instances:movies' = $receipt } | ConvertTo-Json -Compress |
    dotnet user-secrets set --project MovieAPI.Issuer/MovieAPI.Issuer.csproj
@{ 'JwtSettings:InstanceSecret' = $receipt } | ConvertTo-Json -Compress |
    dotnet user-secrets set --project MovieAPI/MovieAPI.Exercise5.csproj
Remove-Variable receipt
```

Start the hosts in separate terminals.

```powershell
dotnet run --project MovieAPI.Issuer --launch-profile https
```

```powershell
dotnet run --project MovieAPI --launch-profile remote
```

In a third PowerShell window, try a login and keep the original token.

```powershell
$issuer = 'https://localhost:7263'
$api = 'https://localhost:7262'
Invoke-WebRequest "$api/health/keys" | Select-Object StatusCode
$login = Invoke-RestMethod "$issuer/api/auth/login" -Method Post -ContentType 'application/json' -Body '{"username":"admin","password":"hemligt"}'
$headers = @{ Authorization = "Bearer $($login.token)" }
Invoke-RestMethod "$api/api/securedata" -Headers $headers
(Invoke-RestMethod "$issuer/.well-known/jwks.json").keys | Select-Object kid, alg
```

Watch the issuer logs for a change in signing key. Repeat the last two commands. The old token should still work. In the remote profile, MovieAPI's Swagger UI accepts the issuer's token and has no local login action.

## Deployment boundaries

| Setting | Owner and meaning |
| --- | --- |
| `JwtSettings__Issuer` | Both hosts use the same exact HTTPS origin, including the port. No path, query or fragment. |
| `JwtSettings__Audience` | Both hosts use the intended API audience. This demo uses `MovieAPI`. |
| `JwtSettings__Mode=Remote` | Each validator uses only RS256 public keys. The default local profile still uses HS256. |
| `JwtSettings__InstanceId`, `JwtSettings__InstanceSecret` | One API process configuration. Use a distinct identifier and credential per instance. |
| `Rotation__Instances__movies` | Issuer's credential for the instance named `movies`. Add one entry for each instance. Supply secrets through a secure configuration provider. |
| `Rotation__IntervalSeconds` | The demo issuer starts a rotation every 60 seconds when there are members. Minimum 30 seconds. Choose a suitable longer interval for a real deployment. |
| `Rotation__StatePath` | Optional absolute path on the issuer to a protected state file in a private, persistent directory. |

The [issuer host](../MovieAPI.Issuer/Program.cs) is a teaching example. Its sample login exists only in Development. Use a real identity system for production. A receipt authenticates the reporting process and its claimed installed IDs. It cannot prove the integrity of a compromised host. Keep clocks synchronized because the lab grants zero expiration skew.

**Restart behavior.** Without a state path the issuer uses temporary keys. Restarting it replaces its keys and invalidates earlier tokens once validators refresh. With a state path, [IssuerKeyStore](Rotation/IssuerKeyStore.cs) uses ASP.NET Core Data Protection to persist the active private key and unexpired previous public keys before switching. Keep the [Data Protection key ring](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/default-settings?view=aspnetcore-10.0) available to the same issuer identity and secure it at rest. A corrupt file fails startup. One issuer owns the file. On restart it abandons any pending candidate, rebuilds membership and waits at least one membership lease before a new rotation.

This protocol covers planned rotation with one issuer. It does not implement multi-issuer consensus, emergency revocation, OAuth or OpenID Connect discovery. The JWKS format is standard. Receipts and leases are application-specific.

## Debug the frontier

Run `dotnet test MovieAPI.Tests --filter FullyQualifiedName~KeyRotationTests`. The [tests](../MovieAPI.Tests/Endpoints/KeyRotationTests.cs) use three isolated API hosts and a controllable clock. Break in `Begin`, `Acknowledge` and `ActivateIfReady` in [KeyRotation.cs](Rotation/KeyRotation.cs). Inspect `frontier` before and after each receipt. The outage and retirement tests advance the clock without sleeping.
