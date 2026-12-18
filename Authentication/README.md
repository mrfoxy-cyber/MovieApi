# Authentication

This .NET 10 class library holds the JWT dependencies for ASP.NET Core applications.
It has no project references. The consuming application supplies configuration,
signing secrets, credential verification and domain-specific rules.

Build the library independently from this directory with `dotnet build`.
Adding a project reference alone leaves authentication disabled.

## Design note for future authorization work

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
