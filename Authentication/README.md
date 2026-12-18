# Authentication

This .NET 10 class library registers JWT bearer authentication for ASP.NET Core applications.
It has no project references. The consuming application supplies configuration,
signing secrets, credential verification and domain-specific rules.

Build the library independently from this directory with `dotnet build`.
Adding a project reference alone leaves authentication disabled.

The default lab host issues and validates HS256 tokens in one process. For
independently deployed validators, follow [RS256 key rotation](KeyRotation.md).
The remote mode obtains public keys over HTTPS and acknowledges installation
before the issuer starts signing with the next private key.

## Register the handler in a host

```csharp
using Authentication.Configuration;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddJwtAuthentication(builder.Configuration.GetSection("JwtSettings"));
builder.Services.AddAuthorization();

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
// Map endpoints here. Use [Authorize] or RequireAuthorization() to require a user.
app.Run();
```

Supply `Issuer`, `Audience` and a Base64-encoded `Secret` containing at least 32
random bytes. [AddJwtAuthentication](Configuration/JwtAuthenticationRegistration.cs)
calls `AddJwtSettings` internally. It selects Bearer as the default scheme,
requires signed HS256 tokens and checks the exact issuer, audience and lifetime.
Expiration is mandatory and the clock skew allowance is zero for this single-host lab.

## Issue identity-only tokens in the lab

For a host that also handles login, register `AddJwtLogin<TVerifier>()` before
`builder.Build()`. Implement [ICredentialVerifier](Login/ICredentialVerifier.cs)
in the host. Return `null` for rejection or a `VerifiedIdentity` containing the
stable account ID and display name from the same credential check.

[IJwtLogin.AuthenticateAsync](Login/JwtLogin.cs) calls the verifier once and
passes the snapshot to the registered signing delegate. The scoped login service
can use a scoped verifier, while every request shares the validated settings.
The signed JWT carries the subject and name for 30 minutes. Its payload is
readable. Keep passwords and private account data out of it.

The demo account and password exchange are for the exercise. For production,
use a standards-based identity provider following
[Microsoft's bearer authentication guidance](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-10.0).

## Resolve roles on demand

MovieAPI registers [RoleAuthorizationHandler](Authorization/RoleAuthorizationHandler.cs)
as a scoped `IAuthorizationHandler` and supplies an `IRoleLookup`. This is optional
for other hosts. See [Program.cs](../MovieAPI/Program.cs) for the registrations.
The handler calls `GetRolesAsync(subject)` once per authorization evaluation
that needs roles. It only passes the verified account ID. The lookup manages
its own timeouts and cancellation. The in-memory demo completes immediately.

A negative decision overrides even a stale role claim.
It leaves `User` unchanged. Use declarative role requirements because
`User.IsInRole` only sees claims already on the principal.

```mermaid
flowchart TD
    A["Request to a protected action"] --> B{"Valid bearer token?"}
    B -->|No| C["401 · Sign in"]
    B -->|Yes| D["User holds the verified ID and name"]
    D --> E{"Role required?"}
    E -->|No| F["Check remaining policy requirements"]
    E -->|Yes| G["MovieAPI looks up current roles by ID"]
    G --> F
    F -->|All pass| H["Run the action"]
    F -->|Any fail| I["403 · Forbidden"]
```

Named policies can use `RequireClaim` to check facts on the principal. For
example, `[Authorize(Roles = "Admin", Policy = "HasUserId")]` requires both
current Admin membership and the signed ID. See the [lab walkthrough](../JWT-Assignment.md#what-should-the-controller-ask-for).

## Future resource authorization

The authorization frontier is the set of facts still needed to decide a policy.
Evaluate trusted identity claims first. Ask the application for a compact,
immutable snapshot only when the decision still depends on resource facts.

For example, consider a policy allowing an administrator or the review owner
to delete a review. If the policy accepts the caller's verified admin role,
the ownership check can be skipped. Otherwise the application can compare
the stored reviewer ID with the person linked to the authenticated account.
The library never needs the review text or a reference to the review entity.

Grant access only when the policy succeeds. Missing evidence cannot satisfy
a required condition. These checks are a design example for a later step.
