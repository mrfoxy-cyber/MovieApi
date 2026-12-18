# JWT authentication lab

**Goal** — Log in through Swagger, receive a signed JWT and use it to call a protected endpoint that greets the authenticated user.

**Current state** — Steps 1–5 are complete. In Development, [try the login and greeting in Swagger UI](#demonstrate-the-assignment) or [use PowerShell](#try-it-locally). Existing movie routes remain public. On a new machine, [configure User Secrets](#development-key) first.

The steps below use the original `https` profile. The optional [key rotation extension](Authentication/KeyRotation.md) moves login to MovieAPI.Issuer and runs MovieAPI as an RS256 validator. It uses a separate `remote` profile.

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

| Project | Responsibility |
| --- | --- |
| [Authentication](Authentication/Authentication.csproj) | Validate JWT settings, issue tokens for verified identities and register the bearer handler. Keep zero project references. |
| [MovieAPI.Exercise5](MovieAPI/Program.cs) | Load settings and secrets, supply the development credential check, wire up services and order the middleware. |
| [MovieAPI.Contracts](MovieAPI.Contracts/MovieAPI.Contracts.csproj) | Define the login request and the `AuthenticateUser` delegate for the controller. |
| [MovieApi.Presentation](MovieApi.Presentation/Controllers) | Handle HTTP input, status codes and the greeting. Read the name from `User`. |
| [MovieAPI.Tests](MovieAPI.Tests) | Verify HTTP behaviour, OpenAPI documents and project independence. |

In [Program.cs](MovieAPI/Program.cs), the host connects [AuthenticateUser](MovieAPI.Contracts/Services/AuthenticateUser.cs) to [IJwtLogin.AuthenticateAsync](Authentication/Login/JwtLogin.cs). A delegate gives the controller one callable operation. The library controls when signing happens. Each application supplies its own [credential verifier](MovieAPI/Login/DemoCredentialVerifier.cs) and [role lookup](MovieAPI/Login/DemoRoleLookup.cs).

### Two requests, two responsibilities

```mermaid
sequenceDiagram
    participant S as Client
    participant L as AuthController
    participant J as JwtLogin
    participant V as MovieAPI verifier
    participant M as ASP.NET Core middleware
    participant C as SecureDataController
    S->>L: POST /api/auth/login with credentials
    L->>J: AuthenticateAsync
    J->>V: VerifyAsync once
    alt Invalid credentials
        V-->>J: null
        J-->>L: No token
        L-->>S: 401
    else Verified demo user
        V-->>J: VerifiedIdentity with ID and name
        J-->>L: Signed token with 30-minute lifetime
        L-->>S: 200 with token
    end
    S->>M: GET /api/securedata with bearer token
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

- [x] Register the default bearer scheme with [AddJwtAuthentication](Authentication/Configuration/JwtAuthenticationRegistration.cs). This calls Step 2's `AddJwtSettings` once.
- [x] Use the validated settings singleton to check the HS256 signature, exact issuer and audience, and token lifetime. Require an expiration time.
- [x] Call the registration method and `AddAuthorization()` before `builder.Build()` in [Program.cs](MovieAPI/Program.cs).
- [x] Insert `app.UseAuthentication()` before `app.UseAuthorization()`. Keep `app.MapControllers()` after both.

#### Follow one request

At startup, `AddAuthentication` chooses the default scheme name, `Bearer`. `AddJwtBearer` associates that name with the JWT handler. The named options for that handler get the same validated `JwtSettings` instance as the token issuer.

```mermaid
flowchart TD
    Request["HTTP request"] --> Handler["Authentication · Bearer handler"]
    Settings["Shared JwtSettings"] --> Handler
    Handler -->|Valid token| User["Set HttpContext.User for this request"]
    Handler -->|Missing or invalid token| Anonymous["No authenticated identity"]
    User --> Policy{"What does the endpoint require?"}
    Anonymous --> Policy
    Policy -->|Public or requirements met| Action["Run endpoint"]
    Policy -->|Identity required and missing| Challenge["401 · Bearer challenge"]
    Policy -->|Authenticated but permission missing| Denied["403 · Forbidden"]
    style Settings fill:#11675f,color:#fff
    style User fill:#24548e,color:#fff
```

The lab uses one host clock for issuance and validation. With `ClockSkew = TimeSpan.Zero`, the handler gives no extra grace period after expiry. Revisit this choice if separate machines issue and validate tokens.

[JwtBearerTests](MovieAPI.Tests/Endpoints/JwtBearerTests.cs) sends signed test tokens through the real middleware with a temporary key. Its public, authenticated and admin-only routes exist only in the test server. Run the tests without SQL Server from the repository root.

```powershell
dotnet test MovieAPI.Tests --filter "FullyQualifiedName~JwtSettingsTests|FullyQualifiedName~JwtBearerTests"
```

### Step 4. Implement the two lab endpoints

- [x] Add [AuthController](MovieApi.Presentation/Controllers/AuthController.cs) with `[AllowAnonymous]` on `POST /api/auth/login`. Missing inputs return `400`. Incorrect credentials or the demo account outside Development return `401`.
- [x] Issue an HS256 JWT containing `sub`, `ClaimTypes.Name`, issuer, audience and a 30-minute UTC validity window. Return `200` with `{ "token": "<JWT>" }`. Keep passwords and roles out of the token.
- [x] Add [SecureDataController](MovieApi.Presentation/Controllers/SecureDataController.cs) with `[Authorize]` on `GET /api/securedata`. Read the name from `User.Identity.Name`.
- [x] Preserve the existing movie routes and their access rules. The demo needs no database migration.

#### Try it locally

From the repository root, start the API with `dotnet run --project MovieAPI/MovieAPI.Exercise5.csproj --launch-profile https`. In a second PowerShell window, run these two requests together. The variable holds the token so you can use it without printing it.

```powershell
$api = 'https://localhost:7262/api'
$body = @{ username = 'admin'; password = 'hemligt' } | ConvertTo-Json
$login = Invoke-RestMethod "$api/auth/login" -Method Post -ContentType 'application/json' -Body $body
Invoke-RestMethod "$api/securedata" -Headers @{ Authorization = "Bearer $($login.token)" }
```

Expect `Grattis admin, du har nått en skyddad endpoint!`. Try `Invoke-RestMethod "$api/securedata"` to see a `401`.

#### Follow the snapshot in the debugger

1. Put a breakpoint in [AuthController.Login](MovieApi.Presentation/Controllers/AuthController.cs). The request contains unverified input. Only the username and password reach the verifier.
2. Step into [JwtLogin.AuthenticateAsync](Authentication/Login/JwtLogin.cs). After `VerifyAsync`, inspect `identity`. A successful check returns the stable ID and account name together. The signing method can use both without reloading the account.
3. Break in [SecureDataController.Get](MovieApi.Presentation/Controllers/SecureDataController.cs) during the second request. Inspect `User.Claims`. ASP.NET Core built this principal from the token. The login request has already ended.
4. Run [LoginTests](MovieAPI.Tests/Endpoints/LoginTests.cs) in the debugger with a breakpoint on `lookup.GetRolesAsync` in [RoleAuthorizationHandler](Authentication/Authorization/RoleAuthorizationHandler.cs). The greeting and the claim-only action skip this line. The Admin action reaches it.

#### What should the controller ask for?

A claim is a fact about the caller. The bearer handler maps the signed subject (`sub`) to `ClaimTypes.NameIdentifier`. MovieAPI uses that stable ID to look up changing roles. The instructor's sample embeds Admin in the token. This implementation keeps membership in MovieAPI so it can change during the token's lifetime.

| Declaration on the action | What needs to be true | Role lookups |
| --- | --- | --- |
| `[Authorize]` | The request has an authenticated user. | 0 |
| `[Authorize(Policy = "HasUserId")]` | The authenticated user has a subject claim. | 0 |
| `[Authorize(Roles = "Admin,Editor")]` | MovieAPI recognizes the subject as either Admin or Editor. | 1 for a verified subject |
| `[Authorize(Roles = "Admin", Policy = "HasUserId")]` | Both the Admin role and the named claim policy must pass. | 1 for a verified subject |

These are examples for future actions. Only the first declaration appears on the lab greeting. [LoginTests](MovieAPI.Tests/Endpoints/LoginTests.cs) uses test-only endpoints to show how one token responds to a role change and how a missing permission claim causes `403`. Register each named policy in the host. A policy can check a claim only if the trusted issuer supplies it.

### Step 5. Connect Swagger UI

- [x] Extend the existing OpenAPI transformers in [MovieDocumentation.cs](MovieAPI/MovieDocumentation.cs). Declare an HTTP `bearer` security scheme with JWT format and apply it to the protected operation. Leave login anonymous.
- [x] Keep the lab URLs exactly as shown above. Document them in the v2 Swagger group and preserve the v3 movie-only document checked by [SwaggerTests](MovieAPI.Tests/Endpoints/SwaggerTests.cs).
- [x] Verify that Swagger shows **Authorize** and sends one `Authorization: Bearer <JWT>` header after the user pastes the raw token.

#### How does Swagger know when to send a token?

Swagger UI is a client. It downloads [the v2 OpenAPI document](https://localhost:7262/openapi/v2.json) to learn how to construct requests. MovieAPI already enforces access through its middleware. Closing Swagger leaves those rules in force.

```mermaid
flowchart TD
    A["Controller attributes"] --> B["DescribeBearerAuthenticationAsync"]
    B --> C["OpenAPI document"]
    C --> D["components.securitySchemes.Bearer · how to send a token"]
    C --> E["GET /api/securedata · when to send it"]
    D --> F["Swagger UI · Authorize"]
    E --> G["Execute protected GET"]
    F -->|"JWT pasted once"| G
    G -->|"Authorization: Bearer …"| H["ASP.NET Core validates the token"]
    A --> I["ASP.NET Core checks the endpoint requirements"]
    H --> I
    I --> J["401, 403 or run the action"]
```

In [MovieDocumentation.Configure](MovieAPI/MovieDocumentation.cs), `AddOperationTransformer` registers a function that runs for each HTTP operation during document generation. Follow it in the debugger while loading the v2 JSON.

1. **Read the action metadata.** `[AllowAnonymous]` or the absence of `[Authorize]` skips the operation. Login and the public movie routes need no bearer header.
2. **Describe the format once.** The first protected operation adds a [bearer security scheme](https://swagger.io/docs/specification/v3_0/authentication/bearer-authentication/) under `components.securitySchemes`. The HTTP scheme tells Swagger to add the word `Bearer`. The JWT format identifies the expected token. No signing key goes into the document.
3. **Reference the scheme where needed.** The protected GET contains `"security": [{ "Bearer": [] }]`. The empty array means there are no OAuth scopes to list. The operation still requires the token. V3 has no protected action, so it has no bearer scheme.

This transformer assumes MovieAPI's single bearer scheme and explicit authorization attributes. Revisit it if the host introduces cookie login, multiple schemes or a fallback policy protecting actions without attributes.

## Demonstrate the assignment

Follow the [local startup instructions](README.md#run-locally), open [Swagger UI](https://localhost:7262/swagger/) and select **Movie API v2**. The steps below were verified in the browser against an isolated Development host.

1. Expand **GET /api/securedata**. Click **Try it out → Execute**. Look for `401` and the response header `WWW-Authenticate: Bearer`.
2. Open **POST /api/auth/login** and click **Try it out**. Execute with `{"username":"admin","password":"wrong"}`. Expect `401` and no token.
3. Change the demo password to `hemligt` and execute again. Expect `200`. Copy only the string inside the quotes in the response's `token` field.
4. Click **Authorize** at the top. Paste the raw token, confirm and close the dialog. This tells Swagger which value to attach to future protected requests. The server checks that value when the request arrives.
5. Execute **GET /api/securedata** again. The generated curl command should contain one `Authorization: Bearer <JWT>` header. The response should be `200` with `Grattis admin, du har nått en skyddad endpoint!`. Keep the actual token out of screenshots.

### Extra checks for MovieAPI

- [x] Automate [login and the greeting](MovieAPI.Tests/Endpoints/MovieLifecycleTests.cs). Include [expired tokens and invalid signatures, issuers and audiences](MovieAPI.Tests/Endpoints/JwtBearerTests.cs). Expect `401` for each invalid token.
- [x] Check that the v2 document describes bearer authentication and the v3 document retains its current paths.
- [x] Check [Authentication.csproj](Authentication/Authentication.csproj) directly. It has zero project references.
- [x] Build the library and solution and run the test suite. To repeat the checks, run these commands from the repository root with the [local prerequisites](README.md#run-locally) installed.

```powershell
dotnet build Authentication/Authentication.csproj
dotnet build MovieAPI/MovieAPI.slnx
dotnet test MovieAPI.Tests/MovieAPI.Tests.csproj --no-build
```

## After the lab — Authorization frontier

The [frontier](Authentication/README.md) contains only facts still needed to decide a policy. The lab's protected endpoint requires an authenticated user, so it needs no review snapshot.

For a future **administrator or review owner** policy, use one policy that allows either condition. Stacking two attributes would require both. If the review is already loaded, compare its reviewer ID with the person linked to the verified account first. A match can skip the role lookup. Otherwise ask MovieAPI for current Admin membership. If the role is already known, check it first to skip an unnecessary ownership lookup. A missing account link cannot establish ownership.

MovieAPI owns that comparison. The reusable evaluator only needs the verified outcome. Keep review text, EF entities and application-specific identifiers inside MovieAPI. Defer a custom rule engine, distributed permission caching and snapshot protection until a concrete use case requires them.
