# Frontiers

I first came across the idea of a *frontier* while working on a traversal algorithm for my mental graph model project. I liked how a small part of a graph could tell me where to look next. I keep coming back to that idea when I think about how I write software.

This document is a snapshot of my thinking. Some ideas have made it into MovieAPI. Others are questions I enjoy exploring and might come back to. I'm keeping them together so I can remember what made each one interesting in the first place.

[Where the idea started](#where-the-idea-started) · [How I generalize it](#how-i-generalize-it) · [What exists in MovieAPI](#what-exists-in-movieapi) · [Ideas to explore](#ideas-to-explore)

## Where the idea started

Imagine I've just explored node A and discovered B and C. I know they exist, but I haven't looked at their neighbours yet. **B and C are the frontier.** When I explore B, I discover D. Now my frontier is C and D.

```mermaid
flowchart LR
    subgraph First["After exploring A"]
        direction LR
        A1((A)) --> B1((B))
        A1 --> C1((C))
    end
    subgraph Next["After exploring B"]
        direction LR
        A2((A)) --> B2((B))
        A2 --> C2((C))
        B2 --> D2((D))
    end
    classDef explored fill:#24548e,color:#fff
    classDef frontier fill:#986515,color:#fff
    class A1,A2,B2 explored
    class B1,C1,C2,D2 frontier
```

Blue nodes have been explored. The gold nodes are the work I can see from where I am. I can keep just their IDs in the frontier if I already have a way to find their neighbours.

## How I generalize it

> Given what I already know, what is the smallest amount of information I need to decide what to do next?

I think of a **frontier** as the smallest useful set of changes, questions or tasks that need attention right now. In a graph, I ask which nodes to visit. In MovieAPI, I ask which changes could affect a rule, which facts are missing, or which API instances still need to confirm an update.

Take a cast change. If I only know that movie 7 changed, I might load its entire cast. If I know that actor 4 left and actor 5 joined, I can already see that the cast didn't grow. I still need to check whether actor 5 already has a credit. Those two edits tell me both what to check and what I can safely skip.

### What I want to preserve

- **Keep it small.** Carry an ID when the receiver already has the facts. Include the relevant values when sending only an ID would force another database read.
- **Make changes easy to inspect.** Preserve which fields changed, which were omitted and which entity each ID belongs to. An immutable snapshot lets several rules examine the same evidence without changing it for one another.
- **Keep it close to the work.** If three services need the same review in one operation, collect their needs together. If a service four calls later might need something else, I'd wait. Coordinating those reads has a cost too.

I use *frontier* a little differently in each example. In the save path it's the edits worth looking at. During key rotation it's the instances still waiting to confirm. The question carries over even when the data structure changes.

## What exists in MovieAPI

The three implementations are independent. I can use these examples to test whether a proposed abstraction actually fits.

| What we know | What can we skip? | What still matters? |
| --- | --- | --- |
| Movie 7 swaps actor 4 for actor 5. Nothing else changes. | Counting the cast to detect growth | Whether actor 5 already has a credit |
| A verified caller is an Admin. Publishing also requires a permission claim. | Looking up the password or fetching the roles again | Whether the policy's required claim is present |
| All API sessions timed out while a signing key was pending. | Waiting for those expired sessions | Whether any live session has installed the candidate |

These are three different moments in a decision. A snapshot records what happened, a plan chooses what to check, and a waiting set tracks outstanding work.

```mermaid
flowchart TD
    Q["Which facts could still change the decision?"]
    Q --> V["One save · immutable edits"]
    Q --> A["One request · declared requirements"]
    Q --> R["One rotation · live sessions"]
    V --> VP["Plan membership check, skip cast count"]
    VP --> VD["Validate the write"]
    A --> AP["Fetch roles once if required"]
    AP --> AD["Evaluate roles and claims"]
    R --> RP["Remove confirmed or expired sessions"]
    RP --> RD{"Candidate ready, no outstanding sessions and at least one live member?"}
    RD -->|Yes| Switch["Switch keys"]
    RD -->|No| Keep["Keep current key"]
```

### Validation preserves evidence

If I change a review from “Good” to “Fine”, the length stays the same. I still
want to know which review changed. Each entry in `WrittenFields` identifies the
entity, row and field, and records whether the write sets it to null. For the
comment, the validator only needs the character count. A title change needs more
information because the uniqueness check has to compare the proposed title.

[FrontierCoverageTests](MovieAPI.Tests/MetaTests/Coverage/FrontierCoverageTests.cs)
generates test values and compares the writes EF tracks with the fields the
frontier records. I still want to think about each new field. A separate
[business test](MovieAPI.Tests/MetaTests/Coverage/FrontierCoverageTests.Business.cs)
asks me to decide whether the usual marker, length or foreign key is enough
or a rule needs something more.

I [benchmarked the capture step](tools/FrontierBenchmark/README.md) to see how
much space this takes. On my x64 run, recording a birth date edit added 56 bytes
to the finished frontier. In a batch, each additional field took 24 bytes.

[ChangeFrontier](MovieAPI.Core/Changes/ChangeFrontier.cs) keeps both the added and removed credit. [PlanValidation](MovieAPI.Services/BusinessRules/BusinessRuleValidator.cs) uses them in two independent calculations. [ActorRules](MovieAPI.Services/BusinessRules/ActorRules.cs) checks membership for the new credit and calculates the net cast change per movie. For movie 7, the change is +1 − 1 = 0. Deleting the two edits after counting would hide the membership check.

Try [AReplacementNeedsMembershipChecksButOnlyNetAdditionsCanExceedTheCastLimit](MovieAPI.Tests/BusinessRules/ChangeFrontierTests.cs). Find movie 7 in `Relationships.Membership` and check that it is absent from `Limits.IncreasedCasts`.

### Authorization evaluates a policy

[RoleAuthorizationHandler](Authentication/Authorization/RoleAuthorizationHandler.cs) reads all declared role requirements so current membership remains authoritative. It returns immediately when there are none. Otherwise it checks the verified subject, fetches roles once and reports each result to ASP.NET Core. The framework owns the overall decision.

Consider the two attributes on [the test edit action](MovieAPI.Tests/Endpoints/LoginTests.cs).

```csharp
[Authorize(Roles = "Admin")]
[Authorize(Roles = "Editor,Publisher")]
```

This means `Admin && (Editor || Publisher)`. Flattening those names into one set loses the grouping. An Admin who is also an Editor satisfies both requirements without being a Publisher. A separate claim policy can still deny access even when every role requirement passes.

### Rotation remembers outstanding work

[KeyRotation](Authentication/Rotation/KeyRotation.cs) is the one implementation that maintains a shrinking set across calls. Its identity is an instance name paired with a process session ID. An exact receipt and a membership timeout both remove entries, for different reasons. Only a receipt confirms installation.

[EmptyFrontierWithoutLiveMembersDoesNotActivateTheNextKey](MovieAPI.Tests/Endpoints/KeyRotationTests.cs) compares two states with identical waiting sets.

| Waiting for | Live members | Candidate | Decision |
| --- | ---: | --- | --- |
| Nobody | 0 | K2 | Keep K1 |
| Nobody | 1, with K2 confirmed | K2 | Switch to K2 |

To follow these examples in the debugger, run the focused tests from the repository root.

```powershell
dotnet test MovieAPI.Tests --filter "FullyQualifiedName~ChangeFrontierTests|FullyQualifiedName~LoginTests|FullyQualifiedName~KeyRotationTests|FullyQualifiedName~ArchitectureTests"
```

## Ideas to explore

These are experiments I might come back to. I'd start with a small example and see whether it makes the code easier to understand, catches a mistake or saves measurable work.

- [ ] [Combine overlapping reads](#combine-overlapping-reads) and measure the database calls and data returned.
- [ ] [Try strongly typed IDs](#try-strongly-typed-ids) in one frontier record and see which mistakes the compiler catches.
- [ ] [Test a shared abstraction](#test-a-shared-abstraction) against a second workflow with independent acknowledgements.
- [ ] [Separate the plan from the engine](#separate-the-plan-from-the-engine) and run one policy with two engines.
- [ ] [Protect the runner's payload](#protect-the-runners-payload) and decide what the runner actually needs to see.
- [ ] [Recover a delivery after a crash](#recover-a-delivery-after-a-crash) without repeating a committed write.
- [ ] [Verify signed receipts](#verify-signed-receipts) and try to detect a missing or altered assignment.
- [ ] [Compare the two ledgers](#compare-the-two-ledgers) and distinguish scheduled cleanup from an unexplained deletion.
- [ ] [Narrow a discrepancy with a Merkle tree](#narrow-a-discrepancy-with-a-merkle-tree) and measure how much the runner has to carry.

### Combine overlapping reads

This is the experiment I'd try first. Imagine three services working on review 42 during the same request.

| Service | Facts it needs |
| --- | --- |
| Authorization | Review ID and reviewer ID |
| Validation | Review ID, movie ID and rating |
| Review policy | Movie ID and creation time |

What if the services brought their requirements to one frontier at the start of the operation? The builder could combine compatible requests, freeze the requirements and fetch the missing fields once. Each service would receive only its own part of the resulting snapshot. The frontier could stay in one place.

I'd compare independent reads with a shared read for the same review. Then I'd repeat the experiment with the review already loaded, and with an early authorization failure. If a caller is denied, fetching extra data up front may waste work or cross an access boundary. I'd count round trips and fields read, check that access rules and results stay the same, and see how much simpler the tests become.

### Try strongly typed IDs

Run the [standalone example](tools/ExploreFrontierIds.cs) with .NET 10 or later. It compares the existing `ReviewEdit` with a proposed typed version. It leaves the application and database unchanged.

```powershell
dotnet run --file tools/ExploreFrontierIds.cs
```

We want to move review 42 to movie 17. Try reversing the arguments. The existing constructor accepts both numbers. Uncomment the line labelled `mistake` to see why the typed constructor rejects the swap.

The [frontier builder](MovieAPI.Data/ChangeTracking/ChangeFrontierBuilder.cs) is a natural place to introduce the types. It knows which tracked property each number came from. I could prepare the first two arguments in the review case like this.

```csharp
var reviewId = new ReviewId(id);
MovieId? movieId = Written<int>(nameof(review.MovieId)) is int value
    ? new MovieId(value)
    : null;
```

Keep the wrappers in [ReviewEdit](MovieAPI.Core/Changes/ChangeFrontier.cs) and the validation plan. When [PendingChangesReader](MovieAPI.Data/Repositories/PendingChangesReader.cs) needs integer keys for the existing EF query, project the typed review IDs to their integer values. A typed dictionary can still use `new ReviewId(previous.Id)` to match returned rows.

- `null` means the movie column was omitted. Preserve that distinction for an archive-only edit.
- A negative ID can represent an unsaved row. Keep temporary keys until Data resolves them.
- Two different movie IDs both have type `MovieId`. The compiler cannot tell which destination the caller intended. The application still checks relationships and permissions.

### Test a shared abstraction

For work with stable identities and independent obligations, a useful model is `pending = required − resolved`. A C# prototype needs only the standard library.

```csharp
var pending = required.ToHashSet();
pending.ExceptWith(resolved);
```

This describes a snapshot of outstanding acknowledgements. Rotation maintains the same information incrementally with `HashSet.Remove`. Validation needs to preserve edits and their multiplicity. Authorization needs groups of alternatives and explicit failure. A shared `IsComplete => pending.Count == 0` would be unsafe even for rotation.

If a second workflow needs to track independent receipts across calls, compare its identity, duplicate handling, expiration and restart rules with rotation. If they match, extract just the bookkeeping. Keep the decision to save, grant access or switch keys with the code that owns that decision.

### Separate the plan from the engine

Could I describe a rule once and change how the application gets the evidence?

Start with a proposed MovieAPI rule. A verified user may delete a review if they own it or currently have the Admin role. Suppose MovieAPI already has the review and the verified account's linked person ID. The review body and password have no bearing on the decision.

| Step | Input | Output | When to run |
| --- | --- | --- | --- |
| Check ownership | Linked person ID and stored reviewer ID | Owner match | First, using the existing snapshot |
| Check Admin | Verified account subject | Current membership | Only if ownership did not establish access |
| Decide | Evidence for this request | Allow, deny or unresolved | After each new fact |

The **plan** describes all possible steps and their dependencies. The **frontier** contains only work needed now. The **engine** dispatches that work to registered handlers. The **policy** decides whether the evidence is sufficient and which step, if any, comes next.

```mermaid
flowchart TD
    S["Verified caller + review snapshot"] --> O{"Ownership established?"}
    O -->|Yes| A["Allow"]
    O -->|No| F["Frontier · check current Admin membership"]
    F --> E["Engine dispatches the registered lookup"]
    E --> R{"Membership result"}
    R -->|Admin| A
    R -->|No Admin role| D["Deny"]
    R -->|Unavailable| U["Unresolved · do not perform the write"]
```

The step that crosses the boundary needs only two small C# records.

```csharp
public sealed record CheckAdmin(string Subject);
public sealed record AdminChecked(bool IsAdmin);
```

The local engine can use [IRoleLookup](Authentication/Authorization/RoleAuthorizationHandler.cs). A remote engine can send the same request to a trusted service. A test engine can return a prepared answer and count calls. All three must agree on the meaning of the subject, the freshness of the result, and how to report failure. Only a successful lookup produces `AdminChecked`. A timeout must leave the request unresolved.

The reusable part is the request and result contract. Keep the branching rule with MovieAPI. A queue can transport a lookup, but a delayed result must still belong to the same decision. For an interactive HTTP request, keep the local engine unless there is a concrete reason to wait for another process.

**Extraction test.** Run the same policy with two engines. An owner should trigger zero role lookups, a non-owner one, and an unavailable role service should never grant access. If the policy has to change when the engine changes, identify which assumption leaked across the boundary before extracting a shared library.

### Protect the runner's payload

I picture a runner carrying a sealed envelope. An agency assigns the delivery and keeps track of what remains outstanding. The runner needs a destination, an assignment ID and a way to bring back a receipt. The recipient needs to understand what's inside.

Keep the subject and decision inputs inside the protected payload. Bind the destination, operation, workflow ID, version and expiry to the protected data and check them at the receiving end. Route only to registered handlers. A runner that needs to branch on a private result must either be trusted to read it or ask the trusted policy for the next step.

For a local checkpoint, [IssuerKeyStore](Authentication/Rotation/IssuerKeyStore.cs) already demonstrates ASP.NET Core Data Protection. Use a [separate purpose](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/consumer-apis/purpose-strings?view=aspnetcore-10.0) for workflow state. A worker with access to the same protector can read that state. Keep decryption keys away from transport-only workers.

An authentic checkpoint can still be stale. On resume, match the expected workflow version, reject replays and recheck facts that may have changed before authorizing a write. In particular, never turn a previously successful Admin check into permanent permission.

### Recover a delivery after a crash

This is a proposed design for durable work across processes. A single in-memory role check needs no delivery ledger.

| Record | Question it answers | What survives a restart |
| --- | --- | --- |
| Agency ledger | What did we assign, and which results have we verified? | Workflow and assignment IDs, intended recipient, operation, plan version, request fingerprint, protected work, delivery attempts and accepted receipt |
| Recipient ledger | What did we commit for that assignment? | Authenticated sender, assignment ID, matching request fingerprint, committed outcome and receipt |

The runner can be replaced. The agency can rebuild its frontier by reading assignments that lack a verified terminal outcome. A verified rejection can end an assignment while the workflow still fails. An ambiguous delivery stays unresolved.

#### Walk through assignment 42

Suppose the agency asks MovieAPI to add a review. Two separate runners could deliver the same request if the first one times out. Both deliveries use assignment 42. Each attempt gets its own attempt ID.

```mermaid
sequenceDiagram
    participant A as Agency
    participant R as Runner
    participant M as MovieAPI
    A->>A: Commit assignment 42 and pending delivery
    A->>R: Dispatch 42
    R->>M: Deliver 42
    M->>M: Commit review and receipt 42 together
    M--xR: Receipt lost
    Note over A: Restart with 42 unresolved
    A->>M: Request the recorded outcome for 42
    M-->>A: Matching receipt for the original review
    A->>A: Verify and persist receipt, then remove 42 from frontier
```

1. **Before dispatch.** The agency durably records the approved work. A runner reads committed assignments. The ledger can serve as a [transactional outbox](https://docs.aws.amazon.com/prescriptive-guidance/latest/cloud-design-patterns/transactional-outbox.html).
2. **At the recipient.** Authenticate the sender. Enforce a unique database constraint on the sender and assignment ID. For new work, check current permissions and preconditions. Commit the review and its recorded outcome in one database transaction. A competing delivery must wait for the outcome or retry after rollback.
3. **On redelivery.** Compare the stored fingerprint with the logical request, including the intended recipient, operation, inputs and plan version. Exclude delivery attempt details. For an identical committed request, return the recorded outcome to an authorized caller. Reject a reused ID with different work. See [safe retries with idempotent APIs](https://aws.amazon.com/builders-library/making-retries-safe-with-idempotent-APIs/).
4. **Before closing the assignment.** Verify that the receipt came from the expected recipient and matches the assignment and fingerprint. Persist that decision before dropping the work from memory.

#### When records disagree

| Agency sees | Recipient reports | Next action |
| --- | --- | --- |
| Unresolved | Matching committed receipt | Verify and record it. Skip the write. |
| Unresolved | No record | A first attempt could still be in flight. Retry only with the same identity and deduplication guarantee. |
| Unresolved | Unreachable | Keep the outcome unknown. Retry with backoff and escalate after the retry limit. |
| Any state | Same identity, different request | Stop and investigate. |
| Verified success | Expected record missing within the retention window | Investigate possible data loss or rollback. Avoid automatically repeating the write. |

Keep deduplication records for the entire accepted retry window and reject expired deliveries. A receipt records what the recipient attests happened. It cannot prove a review still exists or that the caller still has permission today. This example covers effects inside one recipient database transaction. An external side effect needs its own recovery protocol.

### Verify signed receipts

Suppose someone can rewrite the agency database but cannot change the running code, the trusted public keys or the independently retained record of approved work.

#### Try to fool the agency

| Change to the agency ledger | What the agency checks during recovery |
| --- | --- |
| Mark assignment 42 complete without a receipt | Require a valid receipt even for rows already marked complete. |
| Copy the genuine receipt for 41 onto 42 | Compare the signed workflow and assignment IDs with the approved work. |
| Keep ID 42 but replace the review or its destination | Compare the signed request fingerprint with the original approved request. |
| Replace the recipient's public key | Resolve the expected recipient's key from a trust source outside the compromised database. |
| Delete every trace of 42 | Compare with an independently retained record of approved assignments. A signature on a missing row cannot reveal the deletion. |

This changes how the agency rebuilds its frontier. Start from the approved assignments and verify the evidence for each one. Filtering the mutable ledger to only rows marked pending would skip the very rows an attacker hid. Keep contradictory evidence separate for investigation before repeating any write.

#### What the recipient signs

For assignment 42 the recipient records the outcome with the review in one transaction. Release a signed receipt only after the commit succeeds. If the process crashes before delivery, the recipient can reproduce the receipt from that committed record. Bind the recipient, intended agency, workflow ID, assignment ID, plan version, request fingerprint, outcome and result ID. A retry can have a new attempt ID while the logical assignment stays the same.

[JSON Web Signature](https://www.rfc-editor.org/rfc/rfc7515.html) supports signing a payload. A signed JWT can represent the receipt as claims. Use dedicated receipt keys and a distinct receipt type, audience and [validation rules](https://www.rfc-editor.org/rfc/rfc8725.html#section-3.12). An API access token must fail receipt validation and a receipt must fail API authentication. Retain trusted verification keys for the audit period, which may extend well beyond the JWT login lifetime.

#### Where prediction helps

The agency can flag a recipient whose normal receipt delay is two seconds and whose latest deliveries have taken a minute. Begin with a per-recipient delay threshold and a count of unresolved assignments. A model could later prioritize investigations using historical patterns. Always verify receipts, even when the delivery looks routine. A suspicious score alone cannot establish fraud, approve a write or authorize a retry.

### Compare the two ledgers

This is a proposal for the agency. The frontier is a working view that can be rebuilt. Protect the durable assignments and receipts that let us rebuild it. Completing a task removes it from the active view while preserving its history.

#### Give the runner a second job

On a schedule, the runner visits every registered recipient, including recipients for which the agency currently lists no work. Each side independently enumerates its records for an agreed audit window. If the agency asks only about IDs it remembers, it will never ask about a deleted assignment.

Compare assignment IDs, versions, request fingerprints and signed outcomes. Start with compact summaries, then fetch the receipts needed to explain differences. Revisit older windows periodically so a deletion below the latest synchronization point is still detectable. A failed or incomplete scan gives an unknown result. Retry it before declaring a record missing.

| Agency | Recipient | Automatic response |
| --- | --- | --- |
| 42 missing | 42 committed | Verify the receipt against independently retained approval evidence. Recover the record if verified, otherwise flag the discrepancy. Avoid repeating the write. |
| 42 pending | 42 committed | Verify and persist the matching receipt, then close the assignment. |
| 42 pending | No record yet | Check the delivery deadline and any in-flight attempt before considering a retry with the same assignment ID. |
| 42 complete | 42 unexpectedly absent or different | Preserve evidence, block cleanup for 42 and investigate. |

If assignment 42 disappears before its first delivery, the recipient has nothing to report. That is why the [independent approval record](#verify-signed-receipts) still matters. For a database-specific example, see [SQL Server ledger verification with independently stored digests](https://learn.microsoft.com/en-us/sql/relational-databases/security/ledger/ledger-database-verification?view=sql-server-ver17). A digest can reveal a mismatch. Recovery requires a surviving copy.

#### Separate completion from deletion

Ordinary application and runner accounts have no permission to delete history. A dedicated cleanup job may remove retained data only after a verified terminal outcome, a successful reconciliation, expiry of both retention and retry windows, and clearance of any investigation hold. A timeout alone never makes active work eligible. Record cancellation as an explicit outcome.

Before cleanup, record the approved batch ID, policy version, cutoff and exact eligible record IDs in a separately protected audit log. Recheck eligibility at deletion time. Record which deletions actually committed so a crash halfway through a batch can be reconciled. Keep this evidence available after the payload is gone, subject to its own retention policy.

**Prediction exercise.** The cleanup job removes only assignment 41 because it was the only eligible record. Assignment 42 vanishes during the same minute. Both are single deletions. Only 41 has matching authorization and completion evidence. Investigate 42 even though the timing looks normal.

### Narrow a discrepancy with a Merkle tree

The runner can compare groups of receipts before requesting individual records. Hash each group, then recursively hash ordered pairs of child hashes until one **root hash** represents the whole comparison window. This is a [Merkle tree](https://www.rfc-editor.org/rfc/rfc9162.html#section-2.1).

Suppose MovieAPI has receipts 41–48 and the agency has lost receipt 42. Each box below represents the comparison of the same range on both sides.

```mermaid
flowchart TD
    Root["41–48 · different"] --> Left["41–44 · different"]
    Root --> Right["45–48 · match, stop"]
    Left --> Pair["41–42 · different"]
    Left --> Other["43–44 · match, stop"]
    Pair --> Good["41 · match, stop"]
    Pair --> Missing["42 · investigate"]
    classDef match fill:#11675f,color:#fff
    classDef mismatch fill:#a33b32,color:#fff
    class Right,Other,Good match
    class Root,Left,Pair,Missing mismatch
```

The reconciliation frontier starts with one range. Remove each matching range and replace each differing range with its children. At a differing leaf, [compare the two ledgers](#compare-the-two-ledgers). If several branches differ, keep all of them on the frontier. If a recipient goes offline, keep the unfinished comparisons pending.

#### Agree on what to compare

- Compare the shared receipt fields for one recipient at a common cutoff. Exclude local bookkeeping such as delivery attempts. Agree on the exact byte encoding, field order, hash algorithm and tree layout. Distinguish leaves from internal nodes.
- Use fixed ID ranges or stable ID prefixes. Represent absence consistently. Grouping by the current row position would shift later batches whenever a record disappears.
- Maintain hashes as records change to make a routine check cheap. Rebuild periodically from the underlying records to catch changes that bypassed normal updates.
- Authenticate the root together with the recipient, cutoff and comparison format. Check returned branches against that root. Matching roots give evidence of agreement within that scope. A mismatch alone cannot tell which side is correct. Keep independently protected history for cases where both sides lose the same record.
