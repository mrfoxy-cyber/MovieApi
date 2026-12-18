# JWT authentication lab

**Goal** — Log in through Swagger, receive a signed JWT and use it to call a protected endpoint that greets the authenticated user.

**Current state** — The host now loads and validates JWT settings. Login, token validation and the protected endpoint are still pending. On a new machine, [configure User Secrets](#development-key). Continue with [Step 3](#step-3-register-authentication-and-authorization).

The lab brief *Laboration – JWT-autentisering* and its sample `AuthController.cs` define the two HTTP endpoints and the Swagger demonstration. The reusable library, project boundaries and automated checks below are MovieAPI design choices.

## Architecture

MovieAPI runs one ASP.NET Core process. The host supplies configuration and the demo account. The library handles JWT issuance and validation. MovieAPI owns the rules about what a user may do with a movie or review.

### Project references

Each arrow points from a project to a dependency. The diagram shows the references relevant to login.

```mermaid
flowchart LR
    Host["MovieAPI.Exercise5"] --> Auth["Authentication"]
    Host --> Presentation["MovieApi.Presentation"]
    Host --> Contracts["MovieAPI.Contracts"]
    Presentation --> Contracts
    Auth --> Jwt["ASP.NET Core and JWT packages"]
```

| Project | Planned responsibility |
| --- | --- |
| [Authentication](Authentication/Authentication.csproj) | Validate JWT settings, issue tokens for verified identities and register the bearer handler. Keep zero project references. |
| [MovieAPI.Exercise5](MovieAPI/Program.cs) | Load settings and secrets, supply the development credential check, wire up services and order the middleware. |
| [MovieAPI.Contracts](MovieAPI.Contracts/MovieAPI.Contracts.csproj) | Define the login request, response and a small `ILoginService` contract for the controller. |
| [MovieApi.Presentation](MovieApi.Presentation/Controllers) | Handle HTTP input, status codes and the greeting. Read the name from `User`. |
| [MovieAPI.Tests](MovieAPI.Tests) | Verify HTTP behaviour, OpenAPI documents and project independence. |

**Proposed connection.** The host implements `ILoginService` and registers it with dependency injection. Once it verifies the demo credentials, it calls the library's token issuer. This keeps controllers independent of JWT configuration and lets another application reuse the library with its own account system.

### Two requests, two responsibilities

```mermaid
sequenceDiagram
    participant S as Swagger UI
    participant L as MovieAPI login
    participant J as JWT issuer
    participant M as ASP.NET Core middleware
    participant C as SecureDataController
    S->>L: POST /api/auth/login with credentials
    alt Invalid credentials
        L-->>S: 401
    else Verified demo user
        L->>J: Verified name and role
        J-->>L: Signed token with 30-minute lifetime
        L-->>S: 200 with token
    end
    S->>M: GET /api/securedata
    alt Missing or invalid bearer token
        M-->>S: 401
    else Valid token satisfies the policy
        M->>C: Authenticated user
        C-->>S: 200 with a personalized greeting
    end
```

## Implementation checklist

### Step 1. Create the library

- [x] Add the .NET 10 class library to [MovieAPI.slnx](MovieAPI/MovieAPI.slnx) and reference it from the web host.
- [x] Move `Microsoft.AspNetCore.Authentication.JwtBearer` and `System.IdentityModel.Tokens.Jwt` into the library. Keep the patched `Microsoft.Bcl.Cryptography` dependency.
- [x] Build the library independently and build the solution. The eight existing [architecture tests](MovieAPI.Tests/MetaTests/ArchitectureTests.cs) passed at this stage.

### Step 2. Configure the host

- [x] Add a top-level `JwtSettings` section to [appsettings.json](MovieAPI/appsettings.json). Use `MovieAPI` for both issuer and audience in this lab because the API issues and accepts its own tokens.

  ```json
  {
    "JwtSettings": {
      "Issuer": "MovieAPI",
      "Audience": "MovieAPI"
    }
  }
  ```

- [x] Initialize User Secrets on the web host and store `JwtSettings:Secret` outside the repository.
- [x] Generate 32 random bytes for HS256. Store them as Base64 and decode once in [JwtSettings](Authentication/Configuration/JwtSettings.cs).
- [x] Reject missing settings, malformed Base64 and short keys [during startup](MovieAPI/Program.cs). Give HTTP tests independent keys. See [configuration tests](MovieAPI.Tests/Configuration/JwtSettingsTests.cs).

#### Development key

The host's `UserSecretsId` identifies a file under your Windows user profile. The ID is shared in Git. Each developer generates a separate key. In Visual Studio, right-click **MovieAPI.Exercise5 → Manage User Secrets** to inspect the local file. Keep its contents out of logs and screenshots.

On a new machine, run this once from the repository root in PowerShell 7 **only if the key is missing**. Running it again replaces the existing key.

```powershell
$key = [System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32)
@{ 'JwtSettings:Secret' = [Convert]::ToBase64String($key) } |
    ConvertTo-Json -Compress |
    dotnet user-secrets set --project MovieAPI/MovieAPI.Exercise5.csproj
```

In Development, `WebApplication.CreateBuilder` combines JSON configuration and [User Secrets](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets?view=aspnetcore-10.0). The library receives the combined section and keeps one validated key for the host's lifetime. Restart the host after changing settings. User Secrets stores plain text. Outside Development, supply the key through a secure configuration provider such as a secret store that provides `JwtSettings:Secret`.

### Step 3. Register authentication and authorization

- [ ] Expose a registration method in the library. Configure the default bearer scheme with `AddAuthentication(...).AddJwtBearer(...)`.
- [ ] Validate the signature, expected HS256 algorithm, issuer, audience and lifetime. Use one settings source for both the issuer and the bearer handler.
- [ ] Call the registration method and `AddAuthorization()` before `builder.Build()` in [Program.cs](MovieAPI/Program.cs).
- [ ] Insert `app.UseAuthentication()` before the existing `app.UseAuthorization()`. Keep `app.MapControllers()` after both.

### Step 4. Implement the two lab endpoints

- [ ] Add `AuthController` with `[AllowAnonymous]` on `POST /api/auth/login`. Accept `username` and `password`. Use the supplied demo account only in Development. Reject incorrect credentials with `401`.
- [ ] On success, issue an HS256 JWT with `ClaimTypes.Name`, the server-assigned `Admin` role, issuer, audience and a UTC expiration 30 minutes ahead. Return `200` with `{ "token": "<JWT>" }`. Keep passwords out of claims.
- [ ] Add `SecureDataController` with `[Authorize]` on `GET /api/securedata`. Return a JSON message containing the verified name. Any authenticated user satisfies this lab endpoint.
- [ ] Keep existing movie routes and their access rules unchanged. The demo needs no database migration.

### Step 5. Connect Swagger UI

- [ ] Extend the existing OpenAPI transformers in [MovieDocumentation.cs](MovieAPI/MovieDocumentation.cs). Declare an HTTP `bearer` security scheme with JWT format and apply it to the protected operation. Leave login anonymous.
- [ ] Keep the lab URLs exactly as shown above. Document them in the v2 Swagger group and preserve the v3 movie-only document checked by [SwaggerTests](MovieAPI.Tests/Endpoints/SwaggerTests.cs).
- [ ] Verify that Swagger shows **Authorize** and sends one `Authorization: Bearer <JWT>` header after the user pastes the raw token.

## Demonstrate the assignment

Follow the [local startup instructions](README.md#run-locally), open [Swagger UI](https://localhost:7262/swagger/) and select v2. Use the demo credentials from the instructor's sample.

- [ ] Call `GET /api/securedata` before signing in. Expect `401`.
- [ ] Send an incorrect password to `POST /api/auth/login`. Expect `401` and no token.
- [ ] Log in with the demo credentials. Expect `200` with a token string.
- [ ] Copy the token without quotes. Click **Authorize**, paste the token without the word `Bearer`, confirm and close the dialog.
- [ ] Call `GET /api/securedata` again. Verify the bearer header in the request and a `200` response with a greeting containing `admin`.

### Extra checks for MovieAPI

- [ ] Automate the two requests above. Include expired tokens and invalid signatures, issuers and audiences. Expect `401` for each invalid token.
- [ ] Check that the v2 document describes bearer authentication and the v3 document retains its current paths.
- [ ] Check the library's project references directly. The existing architecture test filters dependencies by the `MovieApi` name prefix, so it cannot enforce this entire boundary.
- [ ] Run these commands from the repository root with the [local prerequisites](README.md#run-locally) installed.

```powershell
dotnet build Authentication/Authentication.csproj
dotnet build MovieAPI/MovieAPI.slnx
dotnet test MovieAPI.Tests/MovieAPI.Tests.csproj --no-build
```

## After the lab — Authorization frontier

The [frontier](Authentication/README.md) contains only facts still needed to decide a policy. The lab's protected endpoint requires an authenticated user, so it needs no review snapshot.

For a future **administrator or review owner** policy, first evaluate the trusted admin claim. If it satisfies the policy, skip the ownership lookup. Otherwise MovieAPI can reuse the review loaded by [ReviewRepository](MovieAPI.Data/Repositories/ReviewRepository.cs) and capture its ID and reviewer ID before staging deletion. Compare the reviewer with the person linked to the authenticated account. A missing link cannot establish ownership.

MovieAPI owns that comparison. The reusable evaluator only needs the verified outcome. Keep review text, EF entities and application-specific identifiers inside MovieAPI. Defer a custom rule engine, distributed permission caching and snapshot protection until a concrete use case requires them.
