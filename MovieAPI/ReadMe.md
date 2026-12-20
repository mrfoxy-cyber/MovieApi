# Movie API developer guide

See [local setup](../README.md#run-locally) and [database migrations](../Database-Migrations-Guide.md).
Run the .NET commands in this guide from the repository root.

[Architecture](#architecture) | [Standard validation](#standard-validation) | [Error handling](#handling-validation-errors) | [Rule owners](#where-to-change-a-business-rule) | [Review visibility](#how-review-visibility-works) | [Routes](#routes) | [Responses](#response-names) | [Generated guide](#business-rules) | [Tests](#finding-tests)

## Developer walkthroughs

Open a page in [Documentation](Documentation) directly for offline reading.
To follow links into the generated catalogue and its test scenarios, open the
[developer guides](https://localhost:7262/docs/add-business-rule.html) through the running API in Development.

| What do you want to understand? | Walkthrough | First place to look in the code |
|---|---|---|
| Where does a concept fit in the solution? | [Project map](Documentation/project-map.html) | [MovieAPI.slnx](MovieAPI.slnx) and [Program](Program.cs) |
| How do I add a rule and prove it works? | [Add a business rule](Documentation/add-business-rule.html) | [GenreRules](../MovieAPI.Services/BusinessRules/GenreRules.cs) and [coverage checks](../MovieAPI.Tests/MetaTests/Coverage/BusinessRuleCoverageTests.cs) |
| Who saves a review and when can it roll back? | [Unit of work](Documentation/unit-of-work.html) | [ServiceTransaction](../MovieAPI.Services/ServiceTransaction.cs) and [UnitOfWork](../MovieAPI.Data/Repositories/UnitOfWork.cs) |
| Why does a cast replacement skip the count? | [Change frontier](Documentation/change-frontier.html) | [ChangeFrontierBuilder](../MovieAPI.Data/ChangeTracking/ChangeFrontierBuilder.cs) and [PlanValidation](../MovieAPI.Services/BusinessRules/BusinessRuleValidator.cs) |
| How does one comparison run in SQL and C#? | [Rule expressions](Documentation/rule-expressions.html) | [MovieLimitPlan](../MovieAPI.Contracts/BusinessRules/ValidationPlan.cs) and [MovieLimitCheck](../MovieAPI.Data/Repositories/MovieLimitCheck.cs) |
| Why did an archived review come back? | [Review visibility](Documentation/review-visibility.html) | [ReviewRules](../MovieAPI.Services/BusinessRules/ReviewRules.cs) and [ReviewRefresh](../MovieAPI.Data/Repositories/ReviewRefresh.cs) |

## Architecture

| Project | Responsibility | Project dependencies |
|---|---|---|
| MovieAPI.Core | Domain models, settings, immutable rule snapshots and entity invariants | None |
| MovieAPI.Contracts | Application models, service and repository interfaces, validation inputs and results | Core |
| MovieAPI.Services | Use cases, standard validation, business policies and transaction coordination | Contracts, Core |
| MovieAPI.Data | EF Core mapping, queries, transactions, migrations and SQL procedures | Contracts, Core |
| MovieApi.Presentation | Controllers, JSON Patch conversion, versioned responses and HTTP errors | Contracts, Core |
| Authentication | Signs verified identities, validates bearer tokens and checks roles on demand. See the [JWT lab](../JWT-Assignment.md). | None |
| MovieAPI.Issuer | Optional independent RS256 issuer. See the [key rotation demo](../Authentication/KeyRotation.md). | Authentication |
| MovieAPI.Exercise5 | Application startup, dependency injection, scheduled work and OpenAPI | Composes the application |

[Program](Program.cs) calls [AddMovieUnitOfWork](UnitOfWorkRegistration.cs) to register
the unit of work and both validators. The integration tests for development seeding
and scheduled review refresh use the same registration with their own database contexts.
Data passes one immutable change frontier to [IValidationService](../MovieAPI.Contracts/Validation/IValidationService.cs)
for field checks and [IBusinessRuleValidator](../MovieAPI.Contracts/BusinessRules/IBusinessRuleValidator.cs)
for business rules.
Services call repository interfaces in Contracts. Data implements those interfaces
and handles EF tracking, queries and locks.

For code that constructs Data classes directly, `UnitOfWork` takes a context,
an `IValidationService`, an `IBusinessRuleValidator` and an optional clock.
`MovieRepository` takes a context and an `IValidationService`. See
[TestPersistence](../MovieAPI.Tests/TestDoubles/TestPersistence.cs) for examples.

For a movie PATCH, [MoviePatchMapper](../MovieApi.Presentation/MoviePatchMapper.cs)
converts the submitted operations to typed replacements. [MovieService](../MovieAPI.Services/MovieService.cs)
applies them to a copy and resolves references. The repository receives only the fields
available through [IMovieWrite](../MovieAPI.Contracts/Repositories/WriteModels.cs).

### Validator lifetimes

[AddMovieUnitOfWork](UnitOfWorkRegistration.cs) registers one `ValidationService` and
one `BusinessRuleValidator` per application service provider. Two requests can call
the same validators at the same time. Each request resolves its own `UnitOfWork`
and `MovieContext`. The [review worker](BackgroundServices/ReviewRefreshService.cs)
creates a fresh scope for each run.

[![Two request scopes pass separate change frontiers to the same singleton validators.](Documentation/validator-lifetimes.svg)](Documentation/validator-lifetimes.svg)

[Edit the Mermaid source](Documentation/validator-lifetimes.mmd)

The arrows into the validators show method arguments. Each save attempt builds
its own [change frontier](#the-change-frontier). The unit of work passes it to
`ValidateFields` and `PlanValidation`. Each call creates its own results, including
any mutable error lists or sets of movie IDs. A retry builds a fresh frontier.

| Lifetime | What belongs there |
|---|---|
| Application | Stateless validators and reusable comparisons over supplied facts |
| Request or worker scope | Unit of work, repositories, EF context and change tracker |
| Transaction | Locks and the unit of work's cached copy of the current rule settings |
| Save attempt | Frontier, validation plan, snapshots, errors and review refresh plan |

### Keeping business rules general

**The same facts and settings should give the same decision**, whether the change
comes from a controller, a batch or a scheduled operation. A rule can be specific
to documentaries while applying consistently to every documentary.

For example, [BR-005](../MovieAPI.Services/BusinessRules/ActorRules.cs) compares
`movie.IsDocumentary && movie.CastSize > movie.MaxActors`. With a limit of 10,
a cast of 10 fits and a cast of 11 exceeds the limit. If another transaction supplies
a limit of 12, the same cast of 11 fits. The expression stays the same throughout.

- **Supply changing facts explicitly.** Pass limits, the current year, prior values
  and relevant edits as arguments. Keep movie IDs, user names and example limits
  out of special-case branches. Handle caller permissions in authorization.
- **Keep I/O in Data.** If the rule needs a stored fact, request it in the validation
  plan and have Data load it inside the transaction. A singleton must never capture
  a scoped context, repository, unit of work or request.
- **Keep each evaluation independent.** Use local variables and fresh result
  collections. A `readonly` field can still hold a mutable list. The architecture
  tests reject every non-constant field on either validator, including static fields.
  Review helper methods separately for shared mutable state.
- **Know the enforcement boundary.** A unit-of-work rule covers writes that pass
  through that pipeline. Direct EF saves and direct SQL bypass it. Use a database
  constraint or trigger when the invariant must hold for every writer.

When a decision depends on earlier changes, record those facts in the transaction
or a snapshot. If an implementation must retain per-request state, move that work
to a scoped component and revisit its lifetime before sharing it.

### Tagged service writes

Mark a service implementation method with `[UnitOfWork]` and return
`Task<ServiceResult<T>>`. [ServiceManager](../MovieAPI.Services/ServiceManager.cs)
wraps each write-capable service. Call it through its interface so the
[interceptor](../MovieAPI.Services/ServiceInterceptor.cs) runs. It checks signatures
and binds handlers once per implementation. The cache holds no request data.
Unmarked reads go directly to the service.

For marked methods, [ServiceTransaction](../MovieAPI.Services/ServiceTransaction.cs)
calls the service, saves pending changes on success and completes the result before
commit. A rejected result skips saving. A successful result still completes when
there are no edits.

[UnitOfWork](../MovieAPI.Data/Repositories/UnitOfWork.cs) applies the movie rules
and chooses the retry limit. Its base class,
[TransactionalUnitOfWork](../MovieAPI.Data/Transactions/TransactionalUnitOfWork.cs),
handles SQL transactions and retries. A deadlock can replay the entire
operation, so keep external side effects outside the tagged method.

For a batch of related repository edits, stage them together and call
`SaveChangesAsync` directly. If a tagged service finds unsaved caller edits,
it uses a separate tracker and joins any existing SQL transaction. It sees
persisted rows, including earlier saves in that transaction. The caller retains
its own pending edits for a later explicit save.

## Standard validation

Keep `[Required]` and the other request annotations on DTOs. Put checks for
presence, format and supported ranges in [Services/Validation](../MovieAPI.Services/Validation).
These checks can run on the submitted values without loading stored rows or business settings.

| Input | Owner and checks |
|---|---|
| Movie | [MovieValidation](../MovieAPI.Services/Validation/MovieValidation.cs) checks title format, duration, the creation or update year range and the resolved genre ID. |
| Movie details | [MovieDetailsValidation](../MovieAPI.Services/Validation/MovieDetailsValidation.cs) checks the synopsis and the complete group of fields when details are supplied. |
| Genre | [GenreValidation](../MovieAPI.Services/Validation/GenreValidation.cs) checks a catalog name and whether a movie supplies an ID or a name for lookup. |
| Person or actor | [PersonValidation](../MovieAPI.Services/Validation/PersonValidation.cs) checks first and last names independently. Actors use the same person fields. |
| Budget | [BudgetValidation](../MovieAPI.Services/Validation/BudgetValidation.cs) checks for nonnegative amounts that fit `decimal(18,4)`. |
| Review | [ReviewValidation](../MovieAPI.Services/Validation/ReviewValidation.cs) accepts the defined rating values from 1 through 5. |

[ValidationService](../MovieAPI.Services/Validation/ValidationService.cs) checks annotations for
movie and review service calls, including a proposed movie assembled by PATCH.
`AddMovieWriteValidation` defers these DTO checks to the services so required fields
and incomplete details can appear together in one response.

For genre, actor and person updates, `[ApiController]` returns 400 for invalid
fields before the service runs. For example, a blank genre name returns 400
without a database lookup. A valid name for a missing genre returns 404.

The unit of work also checks fields written by callers that bypass the API.
[TrackedChanges](../MovieAPI.Data/ChangeTracking/TrackedChanges.cs)
captures the [written values](../MovieAPI.Core/Changes/ChangeFrontier.cs) for `ValidateFields`
before loading related rows. A partial write checks only the fields it changes.
For example, correcting a last name leaves the first name alone.

## Handling validation errors

Each failed check returns a [ValidationError](../MovieAPI.Contracts/Validation/ValidationError.cs).
The error carries a message and an optional field. A `ConflictError` identifies a
conflict, and `ActorInUseError` also carries the actor ID. Callers use these types
to decide how to respond.

### Before staging a change

[GenreService](../MovieAPI.Services/GenreService.cs) checks the name before staging
a rename. A failed result keeps `ServiceTransaction` from saving pending edits.

```csharp
var error = ValidationService.ValidateGenreName(request.Name);
if (error is not null) return ServiceResult<GenreDTO>.Failure(error);
```

[ServiceResult](../MovieAPI.Contracts/ServiceResults/ServiceResult.cs) preserves the
message and field and maps the error to `Validation` or `Conflict`. The service can
also accept a repeat operation. For example, `ActorService` treats a duplicate credit
as success when the caller explicitly allows an existing assignment.

Check `IsSuccess` before reading `Value`. Reading it on a failure or before a deferred
save completes throws `InvalidOperationException`. A successful result can return
`false` or, for a nullable result type, `null`.

### During a write

[UnitOfWork](../MovieAPI.Data/Repositories/UnitOfWork.cs) collects the distinct errors
from the first failing stage. Later stages depend on earlier checks passing.

| Stage | Inputs and outcome |
|---|---|
| 1. Route target | Once MVC accepts a request, the service returns 404 if the resource is missing. |
| 2. Fields | Movie and review services check deferred annotations and detail groups. Direct saves check the written fields before any lookup. |
| 3. References | Resolve the genre and check requested keys. Same-save inserts can satisfy references. |
| 4. Relationships | Check titles, cast membership and blocked deletions. One query checks both movie and budget ownership. |
| 5. Minimum and review plan | Check the configured minimum for written amounts, then plan the refresh and lock affected movies. |
| 6. Saved limits | Write inside the transaction. Check cast and budget together against the saved movie. |
| 7. Reviews | Reconcile active reviews, verify protected destinations and complete the response before commit. |

[ThrowIfAny and ThrowIfInvalid](../MovieAPI.Data/Repositories/ValidationErrorExtensions.cs)
translate returned errors into the existing exceptions so direct
repository and unit of work callers keep their error handling. The same check runs
after SQL ranks reviews. A rejected transfer rolls back the edit and the archive
timestamps together.

| Returned error | Exception raised by Data | API outcome |
|---|---|---|
| `ValidationError` for a field | `BusinessRuleValidationException` | 400 with the field and message |
| `ConflictError` | `BusinessRuleConflictException` | 409 with the conflict details |
| `ActorInUseError` | `ActorHasMoviesException` | 409 with the actor-specific message |

[ServiceTransaction](../MovieAPI.Services/ServiceTransaction.cs)
maps these exceptions to a failed `ServiceResult<T>`, preserving all field errors.
Unsupported field descriptors and missing settings required for a save are internal
errors and still raise exceptions. DTO annotations, entity setters and SQL constraints
retain their existing behavior.

When calling a validator directly in C#, check the returned value. `ValidateMovieWrite`
now supplies its detail decision through `out bool writeDetails`. Use that flag only
after success. A response with multiple failures includes an `errors` object keyed by field.
The [validation order tests](../MovieAPI.Tests/BusinessRules/ValidationOrderIntegrationTests.cs)
check the returned fields and the database queries that each stage needs.

The [field integration tests](../MovieAPI.Tests/BusinessRules/FieldValidationIntegrationTests.cs)
compare a blank name rejected by a service with the same error during a direct save.
[Validator tests](../MovieAPI.Tests/Validation/ValidationServiceTests.cs) and
[business rule tests](../MovieAPI.Tests/BusinessRules/BusinessRuleValidatorTests.cs)
assert the errors returned by each rule.

## Where to change a business rule

Start in [Services/BusinessRules](../MovieAPI.Services/BusinessRules).
[BusinessRuleValidator](../MovieAPI.Services/BusinessRules/BusinessRuleValidator.cs)
checks one save using the facts supplied by Data. The API registers it through
[IBusinessRuleValidator](../MovieAPI.Contracts/BusinessRules/IBusinessRuleValidator.cs).

| Rule | Owner in Services |
|---|---|
| BR-001 | [MovieRules](../MovieAPI.Services/BusinessRules/MovieRules.cs) checks title uniqueness within a save and against existing movies. |
| BR-004 | [MovieDetailsRules](../MovieAPI.Services/BusinessRules/MovieDetailsRules.cs) enforces one details record per movie. |
| BR-002, BR-005 and BR-009 | [ActorRules](../MovieAPI.Services/BusinessRules/ActorRules.cs) checks credits, cast limits and deletion. |
| BR-003 | [ReviewRules](../MovieAPI.Services/BusinessRules/ReviewRules.cs) calculates limits, selects movies to refresh and protects transfers and reactivations. |
| BR-006, BR-007 and BR-008 | [BudgetRules](../MovieAPI.Services/BusinessRules/BudgetRules.cs) checks budget ownership, the configured minimum and the documentary maximum. |
| BR-010 and BR-011 | [GenreRules](../MovieAPI.Services/BusinessRules/GenreRules.cs) checks resolved genre identity and deletion. BusinessRuleValidator also checks stored references. |
| BR-012 | [MovieRules](../MovieAPI.Services/BusinessRules/MovieRules.cs) checks the viewing country. [MovieAgeRules](../MovieAPI.Core/Rules/MovieAgeRules.cs) selects its override or falls back to the movie's default age. |

### The change frontier

Controllers bind the request. Services check its target and input, then repositories
stage edits. At save time the unit of work calls
[`_context.ChangeTracker.CaptureChanges()`](../MovieAPI.Data/ChangeTracking/ChangeTrackerExtensions.cs).
The returned [TrackedChanges](../MovieAPI.Data/ChangeTracking/TrackedChanges.cs)
holds the immutable [change frontier](../MovieAPI.Core/Changes/ChangeFrontier.cs)
and temporary key handles. The same path covers a request, a batch across repositories and a direct unit
of work save. Each retry builds a fresh frontier.

[ChangeFrontierBuilder](../MovieAPI.Data/ChangeTracking/ChangeFrontierBuilder.cs) visits each
changed entry once. EF supplies the keys, foreign keys, length limits and modified flags.
For each writable non-key field on an insert or update, `WrittenFields` records
the entity type, row ID, field name and whether the value is null. A partial
update records only the fields EF marks as modified. Clearing a person's birth
date produces a marker with `IsNull` set to true. A name-only edit leaves the
birth date out entirely. Neither edit needs to retain the person's birth date.

The typed collections carry the extra facts the checks use. For a review
comment, the length is enough. For a synopsis, validation also needs to know
whether the text is blank. The frontier keeps neither text. It records inserts
and deletions by key, including both keys for a cast link. Only Data keeps
temporary key handles for checks after the write.

For example, a title edit carries the movie ID and proposed title. The field validator
checks the title text. The business layer checks for repeated titles in the same save
and asks SQL whether another owner exists. Both checks use the same edit.
The frontier also indexes additions and deletions by entity type, so
`changes.Added.For<MovieMetadata>()` distinguishes a new movie from an existing
movie with a corrected year.

For age ratings, the frontier records the default age, override age and viewing
country separately. A change to the minimum age alone needs only a range check.
When the country changes, the business validator checks the code against the
same list the API offers to the editor. Neither check needs a database lookup.

[FrontierCoverageTests](../MovieAPI.Tests/MetaTests/Coverage/FrontierCoverageTests.cs)
discovers writable fields from EF and generates a different value for each
test. It checks insert and update markers, foreign keys, text lengths and
clearing nullable fields. Extend `DifferentValue` when introducing a new type.

The [business checks](../MovieAPI.Tests/MetaTests/Coverage/FrontierCoverageTests.Business.cs)
ask for a decision on each new field, even when the automatic tests pass.
If the marker and any length or foreign key are enough, include the field in
`StandardCaptureIsEnough`. Otherwise, add an assertion for what the consumer
needs. For example, the age rule needs `MovieAgeOverride.CountryCode` in
`ViewingCountries` so it can check which country the editor selected.

Run these checks without a database.

```powershell
dotnet test MovieAPI.Tests --filter "FullyQualifiedName~FrontierCoverageTests"
```

[BusinessRuleValidator.PlanValidation](../MovieAPI.Services/BusinessRules/BusinessRuleValidator.cs)
combines the decisions from the actor, budget, genre and review rules. The
[validation plan](../MovieAPI.Contracts/BusinessRules/ValidationPlan.cs) shares the frontier,
identifies which checks to run and records which movies and lookups each rule covers.

The [index by frontier property](https://localhost:7262/docs/business-rules#frontier)
and each rule's **Frontier dependencies** table use the mappings in
[BusinessRules.xml](../MovieAPI.Core/Documentation/BusinessRules.xml).
The guide links rules that share a validation plan field.
For example, the title, actor deletion and genre deletion checks share the IDs of
deleted movies. The database reader and the validator both use the same
`RelationshipPlan` to decide which links survive the save.

The tables show which edits a calculation reads. Some edits narrow a check or change
the error it returns. A removed credit can offset an addition, and a new genre can
affect how a conflict is reported without triggering a catalog scan. Stored facts,
scheduled review refreshes and SQL constraints are described separately.

| Edit | Facts needed for validation |
|---|---|
| Title | Other owners of the proposed title |
| Synopsis | No stored facts after field checks |
| Release year | Review limits and affected movie IDs |
| Credit added | Exact membership and the cast limit if the cast grows |
| Budget amount | Minimum, documentary ceiling and currency for an over-budget movie |
| Genre on an existing movie | Genre existence and both documentary limits |
| Documentary limit setting | Only the changed rule expands to the entire catalog |

These are validation reads. A successful PATCH also loads cast and active reviews for
the response. A title edit does not recheck an unrelated budget violation created by
direct SQL. A save that edits two movies keeps the scope of each rule separate.
See the [planning tests](../MovieAPI.Tests/BusinessRules/ChangeFrontierTests.cs)
and [SQL checks](../MovieAPI.Tests/BusinessRules/ValidationOrderIntegrationTests.cs).

### How the checks work together

A proposed budget of `9.99999` fails standard validation because it has five decimal
places. A budget of `9.99` fits the column. If `MinMovieBudget` is `10.00`, the business
rule rejects it. Changing that minimum affects the policy while the format stays the same.

[PendingChangesReader](../MovieAPI.Data/Repositories/PendingChangesReader.cs)
reads the requested facts from SQL without revisiting EF entries. Existence checks
return flags or IDs. Review edits need a [before and after snapshot](../MovieAPI.Core/Snapshots/ReviewChangeSnapshot.cs)
because a detached edit may omit its previous movie and archive status.
The unit of work validates those values, locks the affected movies and saves inside one transaction.
After SQL assigns the keys, Data resolves temporary IDs without modifying the frontier.

The [cast](../MovieAPI.Services/BusinessRules/ActorRules.cs) and
[budget](../MovieAPI.Services/BusinessRules/BudgetRules.cs) rules each define one expression over
[MovieLimitFacts](../MovieAPI.Core/Rules/MovieLimitFacts.cs). Services compiles each expression once
for in-memory checks. `MovieLimitPlan.ActiveRules` selects which expressions apply to this save.
[MovieLimitCheck](../MovieAPI.Data/Repositories/MovieLimitCheck.cs) projects the measurements
and current limits into facts. [WhereAny](../MovieAPI.Data/Extensions/QueryableExtensions.cs)
combines the selected rules with `OR` in one SQL query. A movie that violates both limits
appears once and can produce both errors.
The [integration tests](../MovieAPI.Tests/BusinessRules/MovieSnapshotIntegrationTests.cs)
compare the IDs selected by SQL with the in-memory results, including exact limits,
fractional overages, mixed case, character width and trailing spaces.

Data streams the remaining [immutable snapshots](../MovieAPI.Core/Snapshots/MovieLimitSnapshot.cs)
to Services. A movie edit can return both `GenreId` and `BudgetAmount` errors in one 400 response.
When any check reports a conflict, the response is 409. Repeated messages are grouped by field.
The query holds no tracked movie graph. Memory use scales with staged edits and distinct errors.

The unit of work then applies the refresh plan. SQL Server ranks reviews by
creation time and ID and updates archive timestamps in bulk. Services checks the result before commit.
A failed check rolls back both the edits and the refresh.
Calls inside `ExecuteInTransactionAsync` share one SQL transaction. A failed save
or verification prevents further writes and forces rollback even if the caller catches
the exception. The caller can handle a pre-save rejection and continue. Returning a
failed `ServiceResult` from the outer callback rolls back the operation.

To change a limit or a conflict decision, start with a test against the validator using
[immutable snapshots](../MovieAPI.Core/Snapshots) and the
[pending change groups](../MovieAPI.Contracts/BusinessRules/PendingChanges.cs). To change how Data finds affected
rows or locks them, add a LocalDB integration test as well.

[Architecture tests](../MovieAPI.Tests/MetaTests/ArchitectureTests.cs) check compiled
dependencies, repository write signatures, validator fields and object identity across
two scopes. [ChangeFrontierTests](../MovieAPI.Tests/BusinessRules/ChangeFrontierTests.cs)
also runs 100 frontiers through the same validators in parallel and checks that errors
and affected movie IDs stay separate. Run both from the repository root.

```powershell
dotnet test MovieAPI.Tests --filter "FullyQualifiedName~ArchitectureTests|FullyQualifiedName~ChangeFrontierTests"
```

## How review visibility works

The values live in `dbo.BusinessRuleSettings`, row `Id = 1`. The [unit of work](../MovieAPI.Data/Repositories/UnitOfWork.cs)
loads that row on demand and reuses it within a transaction. Saving a settings edit
invalidates the cached copy. SQL Server keeps the [settings history](https://localhost:7262/docs/business-rules#history).

| Question | Where to look |
|---|---|
| Which movies need work? | `ReviewRules.Plan` collects affected movies, including both ends of a transfer. Changing a review limit or the age threshold through the unit of work selects all reviewed movies. |
| How many stay visible? | `ReviewRules.GetReviewLimit` uses the current UTC year minus the release year. The defaults allow 10 through age 20 and 5 from age 21. Both limits are independent. |
| Which reviews stay visible? | [ReviewRefresh](../MovieAPI.Data/Repositories/ReviewRefresh.cs) sends one limit per movie to [dbo.RefreshActiveReviews](../MovieAPI.Data/Sql/Procedures/RefreshActiveReviews.sql). SQL ranks active and archived rows together, newest first. Larger IDs win ties. Undated rows come last. |
| Can a change displace a review? | A new review can. If a transfer or manual reactivation causes an archive at the destination, `ReviewRules.ValidateRefresh` rejects the save and the transaction rolls back. |

For example, a film turns 21 with eight active reviews. The next refresh sets
`ArchivedAtUtc` on the oldest three. The movie now shows five reviews and reports
still count eight ratings. Deleting an active review restores the most recent
eligible archived one. The report now counts seven ratings.

**When visibility changes.** Relevant application writes refresh before commit.
[ReviewRefreshService](BackgroundServices/ReviewRefreshService.cs) checks at startup
and after each interval (10 minutes by default). This covers a new calendar year or a
direct SQL edit. Setting `AutomaticReviewRefreshEnabled` to 0 pauses scheduled scans.
The worker checks the setting again on its next wake. Writes and an explicit
`IUnitOfwork.RefreshActiveReviewsAsync()` still work. A GET returns the reviews
currently marked active, even while a refresh is pending.

**Why keep the procedure.** The application owns the SQL source and installs it by
migration. Ranking in SQL keeps review history in the database. Only the changed
IDs, movie IDs and archive timestamps return to Data. The refresh streams those
changes and retains only tracked updates and potential conflicts. The JSON input
batch grows with the number of selected movies with reviews. A full refresh can
still sort and lock many rows. See the [refresh diagram](Documentation/review-refresh.svg)
and [worked example](https://localhost:7262/docs/business-rules#review-policy).

**Changing providers.** Keep the C# policies and interfaces. Reimplement ranking,
null ordering, locking and transactional updates for the new store. Also review
the [report queries](../MovieAPI.Data/Repositories/ReportRepository.cs), constraints,
collation, settings history, budget and settings triggers, deadlock handling and
provider-specific tests. Direct SQL and direct `DbContext.SaveChangesAsync` bypass
the Services checks. The review worker only reconciles review visibility.

## Routes

The [Blazor startup gate](../MovieApi.Blazor.Presentation/README.md#what-happens-before-the-first-movie-request) calls the anonymous `GET /health/ready` endpoint. Development seeding finishes before the host accepts requests. The endpoint returns 204 when the movie database accepts a connection and 503 when it is unavailable. It reads no movie data and does not check the schema or signing keys.

The [JWT lab](../JWT-Assignment.md#try-it-locally) uses two unversioned paths.
In Development, `POST /api/auth/login` returns a token for the demo account.
Send it as a bearer token to `GET /api/securedata` for a personalized greeting.

Use `/api/v2` as the prefix for these routes. The separate v3 API exposes only
`GET /api/v3/movies/{id}`. Try the [HTTP examples](MovieAPI.http) against a development database.

| Resource | Operations |
|---|---|
| Movies | GET and POST `/movies`. GET, PUT, PATCH and DELETE `/movies/{id}`. See [movie details](#movie-details-in-v2) for the nested resource. |
| Actors | GET `/actors`. POST `/actors/Create`. GET, PUT and DELETE `/actors/{id}`. POST `/movies/{movieId}/actors/{actorId}` to add a credit. |
| Persons | GET `/persons`. GET and PUT `/persons/{id}`. |
| Genres | GET and POST `/genres`. GET, PUT and DELETE `/genres/{id}`. |
| Reviews | GET `/reviews`. GET and DELETE `/reviews/{id}`. GET and POST `/movies/{movieId}/reviews`. |
| Reports | GET under `/reports/` using `movies/average-ratings`, `movies/top5pergenre`, `movies/with-most-reviews`, `movies/longest-per-country`, `actors/most-active` or `genres/popular`. The prefix `/api/reports/` also works. |

For paged lists, use `?page=1&pageSize=10`. Page numbers start at 1.
The maximum page size is 100. Values below 1 return HTTP 400.
[PagingParameters](../MovieAPI.Contracts/Pagination/PagingParameters.cs) defines these inputs.
[ToPagedResultAsync](../MovieAPI.Data/Extensions/PaginationExtensions.cs) counts the matches
and returns the requested page as a [PagedResult](../MovieAPI.Contracts/Pagination/PagedResult.cs).

Review lists and nested reviews include active rows. GET by review ID returns
HTTP 404 with `code` set to `REVIEW_ARCHIVED` or `REVIEW_NOT_FOUND`. DELETE removes
either an active or an archived review permanently, including its rating.

## Movie age ratings

The `AddMovieAgeRatings` migration gives existing movies a default minimum age of 18. New movies also start at 18 unless a different age is provided. A reviewer can change it by editing the movie. Adding a star review has no effect on the minimum age.

Use `GET /api/v2/movies/age-options` to obtain the initial age, maximum and available viewing countries. Supply the following fields alongside the usual movie fields on POST or PUT.

```json
{
  "defaultMinimumAge": 12,
  "ageOverrides": [
    { "countryCode": "SE", "minimumAge": 15 },
    { "countryCode": "FI", "minimumAge": 0 }
  ]
}
```

- Ages are whole numbers from 0 to 99. Zero means all ages. Each movie can have one override per country. Codes are trimmed and uppercased before validation.
- PUT preserves omitted or null age fields. A supplied array replaces the overrides, so `[]` removes them all. The database enforces uniqueness per movie and country and removes overrides when the movie is deleted.
- `GET /api/v2/movies?viewingCountry=SE` and `GET /api/v2/movies/{id}?viewingCountry=SE` return the effective `minimumAge`. The example above gives 15 in Sweden, 0 in Finland and 12 elsewhere. The default response includes the stored default and overrides. With `withDetails=false` those two fields are omitted, and the effective age is only included when a viewing country is supplied.
- The viewing country is independent of the production country. This preview does not authorize or restrict access to a movie.

## Request and response DTOs

SQL Server generates IDs for new records. PUT uses the ID from the URL.
For example, `POST /api/v2/actors/Create` accepts this body

```json
{
  "name": "Alex",
  "lastName": "Rivera",
  "stageName": "Alex Rivers"
}
```

The API returns HTTP 201 with the generated actor ID in the response and a
`Location` header for the new actor. Stage name and birth date are optional.

| Resource | POST body | PUT body | GET by ID |
|---|---|---|---|
| Actors | `ActorCreateDTO` | `ActorUpdateDTO` | `ActorDTO` |
| Persons | — | `PersonUpdateDTO` | `PersonDTO` |
| Genres | `GenreCreateDTO` | `GenreUpdateDTO` | `GenreDTO` |
| Movies (v2) | `MovieCreateDTO` | `MovieUpdateDTO` | `MovieLookupResponse` |
| Reviews | `ReviewCreateDTO` | — | `ReviewDTO` |

Relationship IDs such as `genreId` and `reviewerId` identify existing records.

### Response names

Shared application types in [Contracts/DTOs](../MovieAPI.Contracts/DTOs) use `DTO`.
Types built specifically for HTTP in [Presentation/Responses](../MovieApi.Presentation/Responses)
use `Response`. Keep the public response name and its file name aligned.
The nested movie sections live with their parent response.

| HTTP result | Presentation type | JSON |
|---|---|---|
| GET `/api/v2/movies` | `PagedResult<MovieLookupResponse>` | A page of movies with details, cast and active reviews by default |
| GET `/api/v2/movies/{id}` | `MovieLookupResponse` | Movie metadata with optional flat detail fields, `actors` and `reviews` |
| GET `/api/v2/movies/{id}/details` | `MovieDetailResponse` | `movie` (`MovieMetadataResponse`), `details` (`MovieDetailsSectionResponse` or null), `actors` and `reviews` |
| PATCH `/api/v2/movies/{id}` | `MoviePatchResponse` | The same fields plus `message`, `patchedFields` and `reviewLimitNotice` when a year change archived or restored reviews |
| GET `/api/v3/movies/{id}` | `MovieV3Response` | `id`, `title` and `releaseYear` |
| PUT or DELETE `/api/v2/actors/{id}` | `ActorChangeResponse` | `message` and `actorId` |

Both v2 movie routes let you choose the cast, reviews and details independently.
The list includes all three by default. The single movie lookup defaults to omitting the cast.
On the list, adding `personId` also uses the cast and review flags to select movies.

| Parameter | List default | By ID default | When false |
|---|---|---|---|
| `withActors` | `true` | `false` | Omit the `actors` collection. |
| `withReviews` | `true` | `true` | Omit the `reviews` collection. |
| `withDetails` | `true` | `true` | Skip the details view and omit `synopsis`, `languageId`, `language`, `budgetAmount`, `currencyId` and `currency`. |

Use `GET /api/v2/movies?withActors=false&withReviews=false&withDetails=false`
for a page of metadata, including country and genre. All search filters still
apply. The API selects the page before loading the cast
and active reviews in one query per requested collection.

When requested, missing details appear as null fields and
empty collections appear as arrays. The separate `/details` route always
returns the nested details section, cast and active reviews.

Check the `MovieLookupResponse` model when regenerating a client from OpenAPI.

### Filter movies by cast member

Suppose Lucia Kull performs as Great Rossio and as Luna. Another actor's personal
name is Great Rossio. Choose the field you want to search on `GET /api/v2/movies`.

| Query | Matches |
|---|---|
| `?actor=Lucia%20Kull` | Movies credited to Lucia under either name |
| `?stageName=Great%20Rossio` | Movies credited under the stage name Great Rossio |
| `?actor=Great%20Rossio` | Movies featuring someone whose personal name is Great Rossio |
| `?actorId=42` | Movies credited to the acting identity with ID 42 |

Names can be shared. Use the actor ID from `GET /api/v2/actors` to select one identity.
When combining these filters, a single cast member must match all of them.
Each matching movie appears once. Set `withActors=false` to hide the cast while filtering.

### Find movies a person acted in or reviewed

Use the ID from `GET /api/v2/persons` as `personId` on `GET /api/v2/movies`.
The same person can have several acting identities. The search covers them all.
Only active reviews count. Each matching movie appears once, and its requested
collections contain only the selected person's credits and active reviews.

| Query | Movies returned |
|---|---|
| `?personId=7` | The person both acted in and reviewed the movie. Both flags default to true. |
| `?personId=7&withReviews=false` | The person acted in the movie, regardless of reviews. |
| `?personId=7&withActors=false` | The person reviewed the movie, regardless of acting credits. |
| `?personId=7&withActors=false&withReviews=false` | The person acted in the movie, reviewed it, or did both. Neither collection appears. |

`withDetails` controls the detail fields independently of the person's roles.
Without `personId`, the flags only change the fields returned.

### Internal creation times

SQL Server sets `CreatedAtUtc` in UTC when EF inserts a row or a SQL insert
omits the column. This includes actor assignments and business rule settings.
EF preserves the original value on edits. Both API versions keep this field
out of requests and responses.

Rows that predate the migration have `NULL` because their creation times
were never recorded. For reviews with known timestamps, use `CreatedAtUtc`
and then `Id` to break ties. An ID alone cannot establish the exact order
of historical reviews. Undated reviews are archived first, in increasing ID order.

### Movie details in v2

| Request | Behaviour |
|---|---|
| POST `/api/v2/movies` | Create the movie. Include all four detail fields at the top level to create details at the same time. |
| PUT `/api/v2/movies/{id}` | Replace title, year, duration, genre and country. Existing details, budget, actors and reviews stay in place. |
| GET `/api/v2/movies/{id}/details` | Return `movie`, `details`, `actors` and `reviews`. A movie without details has `"details": null`. |
| PUT `/api/v2/movies/{id}/details` | Supply all four fields in `MovieDetailsUpdateDTO`. Creation returns 201 with a Location header. Replacement returns 204. |
| DELETE `/api/v2/movies/{id}/details` | Remove the details and their budget. Return 204 on success or 404 if either the movie or its details are missing. |
| PATCH `/api/v2/movies/{id}` | Update movie fields and existing details in one transaction. |

Set `country` to `null` to clear it. Omitting it in a PUT clears it too, while a
PATCH that omits it keeps the previous value. Country text is trimmed, so an
empty or whitespace-only string is stored as `""`. Development seeding leaves
existing movies and reviews unchanged.

Use the details PUT for this body, choosing existing language and currency IDs.

```json
{
  "synopsis": "Two siblings board the last ferry home.",
  "languageId": 1,
  "budgetAmount": 500000,
  "currencyId": 1
}
```

For PATCH, send `application/json-patch+json`. For example, change the title and
the budget of a movie that already has details in one request.

```json
[
  { "op": "replace", "path": "/movie/title", "value": "Last Ferry" },
  { "op": "replace", "path": "/details/budgetAmount", "value": 550000 }
]
```

The original flat paths such as `/title` and `/budgetAmount` also work.
If `details` is null, create the details first with `PUT /api/v2/movies/{id}/details`.
Patching missing details returns HTTP 400 even if you supply all four fields.
No changes in that request are saved. You can still patch movie fields on their own.
PATCH returns the same nested objects as GET on the details route, plus
`message` and `patchedFields`. The ordinary GET by movie ID keeps its flat response.
Clients that used to send details with a movie PUT should move those changes
to the details route or use PATCH for a combined edit.

## Business rules

The five [developer walkthroughs](#developer-walkthroughs) are standalone HTML files
in [Documentation](Documentation) with a shared stylesheet. To add a page, link it in
the guide navigation, register its filename in [MovieDocumentation](MovieDocumentation.cs)
and add it to the [catalogue navigation](../tools/BusinessRules.xslt) and
[Swagger tests](../MovieAPI.Tests/Endpoints/SwaggerTests.cs).

In Development, open [Swagger UI](https://localhost:7262/swagger/) using the HTTPS
launch profile. In v2, expand **How a movie PATCH works** to see how the interceptor,
unit of work and both validators handle a successful write or a rollback. Both versions link to
the [sequence diagram and walkthrough](https://localhost:7262/docs/business-rules#write-path)
and the [business rules and test plan](https://localhost:7262/docs/business-rules).
Expand **How the background service and unit of work share review refresh** in v2
to compare immediate and scheduled updates. Both versions link to the
[review refresh walkthrough](https://localhost:7262/docs/business-rules#review-refresh)
and [why SQL Server ranks reviews](https://localhost:7262/docs/business-rules#review-policy).
The v2 document also links directly to [Report calculations](https://localhost:7262/docs/business-rules#reports).

The guide covers [standard validation and business rules](https://localhost:7262/docs/business-rules#fields),
[error handling](https://localhost:7262/docs/business-rules#errors),
[settings](https://localhost:7262/docs/business-rules#settings),
[transactions](https://localhost:7262/docs/business-rules#transactions) and
[scale assumptions](https://localhost:7262/docs/business-rules#scale).
Link to a rule such as [BR-003](https://localhost:7262/docs/business-rules#BR-003)
or a scenario such as [BR-003-T01](https://localhost:7262/docs/business-rules#BR-003-T01).
Expand the code and test sections for source locations. Run xUnit for the results.

Both Swagger versions link to [Implementation documentation](https://localhost:7262/docs/business-rules#implementation).
Edit the `/// <summary>` and `/// <remarks>` on a service, repository, unit of work
or contract and rebuild the API. The guide reads the compiler XML from Services,
Data, Core, Contracts and the API's background services, including comments on internal types and private helpers.
Expand a type to see its documented members.

Edit [BusinessRules.xml](../MovieAPI.Core/Documentation/BusinessRules.xml) for
rules and walkthroughs. Use `<p doc="ReportRepository.Genres" />` to reuse a comment
in the guide. The same `doc` attribute works on steps and table rows. Missing or
ambiguous references fail the build. The compiler includes the shared `<design>`
topics through `BusinessRuleSettings` and the rules through Core models. Building the API
combines these with marked code and tagged tests in one HTML page beside the assembly.

To change the scope of a rule, update
[PlanValidation](../MovieAPI.Services/BusinessRules/BusinessRuleValidator.cs)
and its rule helpers. Read simple values directly from the frontier. Keep the
two documentary predicates as expressions so EF can translate them into SQL.

Document each frontier path and its plan field under the relevant `<businessRule>`
in [BusinessRules.xml](../MovieAPI.Core/Documentation/BusinessRules.xml).
For example, the cast limit uses both additions and removals to calculate net growth.

```xml
<input path="AddedCredits" target="IncreasedCasts" />
<input path="RemovedCredits" target="IncreasedCasts" />
```

List shared mappings under each rule that uses the field. The build rejects missing,
incomplete or duplicate mappings within a rule. The
[guide tests](../MovieAPI.Tests/MetaTests/Coverage/BusinessRuleCoverageTests.cs)
check path names, plan field coverage and links. These mappings are maintained by
hand. Update the planning and SQL tests to verify what each edit actually does.

The [singleton validators](Documentation/validator-lifetimes.mmd),
[PATCH sequence](Documentation/write-path.mmd) and
[review refresh flowchart](Documentation/review-refresh.mmd) use pre-rendered SVGs
so Swagger works offline. After editing a diagram, regenerate its SVG from this
directory with Mermaid CLI and commit both files together.

```sh
mmdc -i Documentation/validator-lifetimes.mmd -o Documentation/validator-lifetimes.svg
mmdc -i Documentation/write-path.mmd -o Documentation/write-path.svg
mmdc -i Documentation/review-refresh.mmd -o Documentation/review-refresh.svg
```

### Recording an open question

Keep the original wording intact. Under the rule in [BusinessRules.xml](../MovieAPI.Core/Documentation/BusinessRules.xml),
use the optional fields below to distinguish an assumption from an agreed requirement.

```xml
<status>Needs clarification</status>
<assumption>Each ActorId represents a separate performing identity.</assumption>
<edgeCase testCase="BR-002-T04">Can one person have two credits in the same cast?</edgeCase>
```

The page lists rules marked `Needs clarification` at the top. Add one `assumption`
or `edgeCase` per item. Omit the optional `testCase` link if the scenario has no test yet.
The coverage check verifies that linked scenarios belong to the same rule.
Keep `interpretation` aligned with the current behavior. A passing test records that
behavior. Only change the status to `Clarified` once the requirement is settled.
An omitted status means no decision has been recorded.

### Adding a rule

For a complete example, follow [How to add a business rule](Documentation/add-business-rule.html).
It includes a failing test, the validator change and the matching catalogue entry.
Use the checklist below when registering your own rule.

1. Copy a `<businessRule>` entry in the XML file and give it a unique ID.
   List the layers in `enforcedBy` and the relevant methods or constraints in `source`.
   Describe the steps in `<implementation>` and explain the choice of layers and
   trade-offs in `<enforcementRationale>`.
   Use `<enforcementScope>` to describe which writes and databases the guarantee covers
   and where it ends. Keep assumptions
   about future requirements in `<assumption>`.
   Add the frontier paths and plan fields as described above.
   Group scenarios under `<requiredTests type="…">`. Give each scenario a stable ID
   using the rule ID and a suffix such as `-T01`. Keep existing IDs when reordering.

```xml
<requiredTests type="Service integration">
  <test id="BR-001-T01">A duplicate POST preserves the original movie and creates no new movie.</test>
  <test id="BR-001-T02">A conflicting PUT or PATCH leaves both movies unchanged.</test>
  <test id="BR-001-T03">A movie can change the capitalization of its own title.</test>
</requiredTests>
```

2. Reference it on the relevant Core model or property so the C# compiler includes
   the rule in `MovieAPI.Core.xml`. For example, the reviews collection uses

```csharp
/// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-003']" />
```

3. Use that ID around each implementation block, as in `ReviewRules.Plan`.

```csharp
// BR-003 start
// A limit change affects all movies. A year change affects the edited movie.
var plan = new ReviewRefreshPlan { AllMovies = changes.RefreshAllReviews };
plan.MovieIds.UnionWith(changes.MoviesWithChangedYear);
// BR-003 finish
```

Use one marker per line. Notes are optional and can repeat inside a block.
Use separate blocks for separate checks, even when they share an ID. Do not nest blocks.
For SQL files use `-- BR-003 start`, `-- BR-003 notes: ...` and `-- BR-003 finish`.
The guide reads current source files and excludes historical migrations and rollback scripts.

4. Link the tests with the traits below. The build reads the test source and
   [page template](../tools/BusinessRules.xslt) automatically.

## Finding tests

For changes to response types, run the Swagger and HTTP tests. For changes to
the age threshold or archive policy, run both the validator and BR-003 tests.
The HTTP and database integration tests use Windows LocalDB.

```powershell
dotnet test MovieAPI.Tests --filter "FullyQualifiedName~SwaggerTests|FullyQualifiedName~MovieDetailsHttpTests|FullyQualifiedName~MovieLimitHttpTests"
dotnet test MovieAPI.Tests --filter "FullyQualifiedName~ValidationServiceTests|FullyQualifiedName~BusinessRuleValidatorTests"
dotnet test MovieAPI.Tests --filter "BusinessRule=BR-003"
```

The folders in [MovieAPI.Tests](../MovieAPI.Tests) group tests by what they check.
Start with [MetaTests](../MovieAPI.Tests/MetaTests) when you change the testing
infrastructure itself.

| Folder | What belongs here |
| --- | --- |
| [MetaTests](../MovieAPI.Tests/MetaTests) | Tests of rule coverage, automatic assertions, fixture parsing and data generation |
| [Validation](../MovieAPI.Tests/Validation) | Field errors, rating and year ranges, precision and completeness of movie details without a database |
| [BusinessRules](../MovieAPI.Tests/BusinessRules) | Movie rules, database constraints and review reconciliation after direct SQL edits |
| [Controllers](../MovieAPI.Tests/Controllers) | Unit tests that call controller methods directly |
| [Endpoints](../MovieAPI.Tests/Endpoints) | HTTP requests, API versioning, reports and response contracts |
| [Services](../MovieAPI.Tests/Services) | Service behavior, transactions and PATCH operations |
| [Repositories](../MovieAPI.Tests/Repositories) | Repository queries and movie dataset readback through SQL Server |
| [Fixtures](../MovieAPI.Tests/Fixtures) | Shared setup, automatic checks, sample data and SQL files |
| [TestDoubles](../MovieAPI.Tests/TestDoubles) | Repository stubs and the in-memory unit of work |

### Tests of the testing infrastructure

| Within `MetaTests` | What the tests check |
| --- | --- |
| [Coverage](../MovieAPI.Tests/MetaTests/Coverage) | Every test has one priority, every scenario has a matching test and every rule has a Critical fixture test. |
| [Assertions](../MovieAPI.Tests/MetaTests/Assertions) | `[CriticalAsserts]` and `[VerifyFixtureData]` catch violations, and `[SkipNameFor]` only allows the intended name change. |
| [FixtureData](../MovieAPI.Tests/MetaTests/FixtureData) | The fixture reader and builders load the right people, movies and reviews from the datasets. |

Run all three groups or just the automatic assertion tests from the repository root.

```powershell
dotnet test MovieAPI.Tests --filter "FullyQualifiedName~MovieAPI.Tests.MetaTests"
dotnet test MovieAPI.Tests --filter "FullyQualifiedName~MovieAPI.Tests.MetaTests.Assertions"
```

### Test priorities and rule coverage

Give each test one priority. Apply it to the class if every test has the same priority.
For mixed classes, put the priority on each method.

| Priority | What a failure puts at risk |
| --- | --- |
| Critical | Business rules, data integrity, saving and rollback |
| High | HTTP response contracts and version compatibility |
| Normal | Routine controller behavior, queries and parameter handling |

Put `BusinessRule` and `TestCase` on the method that checks the scenario. Set
`TestType` once on the class or method using the type from the XML. Keep each
literal trait on its own line so the build can find it.

```csharp
[Fact]
[Trait("Priority", "High")]
[Trait("TestType", "HTTP")]
[Trait("BusinessRule", "BR-010")]
[Trait("TestCase", "BR-010-T02")]
public async Task GenreInUseReturns409ProblemDetails()
```

A theory can run several inputs for one scenario. Filtering by `BR-001-T02`
runs both PUT and PATCH. If a method checks two rules, give it both pairs of
`BusinessRule` and `TestCase` traits. Run these commands from the repository root.

```powershell
dotnet test MovieAPI.Tests
dotnet test MovieAPI.Tests --filter "Priority=Critical"
dotnet test MovieAPI.Tests --filter "BusinessRule=BR-010"
dotnet test MovieAPI.Tests --filter "TestCase=BR-001-T02"
dotnet test MovieAPI.Tests --filter "FullyQualifiedName~BusinessRuleCoverageTests"
```

[BusinessRuleCoverageTests](../MovieAPI.Tests/MetaTests/Coverage/BusinessRuleCoverageTests.cs)
checks the compiled test attributes against Core's XML.
Every scenario needs a method with its exact case ID, parent rule and test type.
Each rule also needs at least one Critical test on a `DatabaseFixture` class with `[CriticalAsserts]`.
Missing model includes, unknown IDs, skipped rule tests and
missing or conflicting priorities fail the check. Run the full suite or the Critical
group to include this check. A rule filter alone runs only the linked tests.

The guide lists test links. Test results come from the test run. Review the assertions
when a rule changes.

### Business rules with real fixture data

Run all the business rule integration tests or just the ones for a single rule.
These tests use a temporary SQL Server LocalDB database per test case.

```powershell
dotnet test MovieAPI.Tests --filter "Category=Integration&FullyQualifiedName~MovieAPI.Tests.BusinessRules"
dotnet test MovieAPI.Tests --filter "Category=Integration&BusinessRule=BR-005"
```

| Rules | What the tests do |
| --- | --- |
| [BR-001 title conflicts](../MovieAPI.Tests/BusinessRules/MovieTitleConflictIntegrationTests.cs) | Reject duplicate titles on POST, PUT and PATCH. `[VerifyFixtureData]` checks that all original movie data, including the cast and reviews, survives unchanged. |
| [BR-001, BR-002, BR-005, BR-006, BR-008](../MovieAPI.Tests/BusinessRules/MovieRuleIntegrationTests.cs) | Check title changes, two actor aliases for one person in the same cast, documentary limits and budgets. The `CastLimits` dataset pairs an eleven-actor drama with a nine-actor documentary. |
| [BR-003](../MovieAPI.Tests/BusinessRules/ReviewLimitIntegrationTests.cs) | Add reviews through the service and directly through SQL, including concurrent writes. |
| [BR-001, BR-002, BR-004, BR-007, BR-008, BR-009, BR-010](../MovieAPI.Tests/BusinessRules/DatabaseConstraintIntegrationTests.cs) | Run [SQL writes](../MovieAPI.Tests/Fixtures/Sql/Constraints) that violate a key, index or check constraint. Check the exact constraint and verify the original fixture data. |
| [BR-011 existing genre](../MovieAPI.Tests/BusinessRules/FieldValidationIntegrationTests.cs) | Reject a movie with a missing or unknown genre ID and roll back the entire save. |
| [BR-012 age ratings](../MovieAPI.Tests/Endpoints/MovieAgeRatingTests.cs) | Check country overrides and fallback through HTTP. [Standalone saves](../MovieAPI.Tests/BusinessRules/FieldValidationIntegrationTests.cs) also cover unsupported countries, rollback and partial edits. |

### Movie datasets

Tests that inherit `DatabaseFixture` can create a group of movies, one specific
movie, or a minimal movie for testing reviews. Each example is an independent setup.

```csharp
var movies = await CreateMoviesAsync(dataset: "MixedGenres");
var firstTwo = await CreateMoviesAsync(dataset: "Documentaries", movieCount: 2);
var single = await CreateMovieAsync(movieKey: "m02", reviewCount: 9);
var rated = await CreateMovieAsync(movieKey: "m04", dataset: "MixedRatings");
var minimal = await CreateMovieAsync(reviewCount: 9);
```

| File | What to edit |
| --- | --- |
| [Movies.txt](../MovieAPI.Tests/Fixtures/Data/Movies.txt) | One row per movie, including duration in seconds, genre, language, budget, currency and synopsis. |
| [MovieCast.txt](../MovieAPI.Tests/Fixtures/Data/MovieCast.txt) | Link movie keys to people in `Persons.txt`. Omit a movie for an empty cast. |
| [MovieDatasets.txt](../MovieAPI.Tests/Fixtures/Data/MovieDatasets.txt) | Group movies by name and choose a review dataset and count for each movie. |

```text
Dataset       | MovieKey | ReviewDataset | ReviewCount
Documentaries | m02      | Default       | 9
Documentaries | m03      | MixedRatings  | 3
Documentaries | m05      | Default       | 0
```

`CreateMoviesAsync` selects a **movie dataset**. It uses all its rows or the first
`movieCount` sorted by movie key. Within each movie, `ReviewDataset` selects pairs
from `ReviewPairs.txt`. Movie keys can appear in different datasets with different
review counts. Every named group gets a LocalDB test that reads the movies back
through the repository and SQL view. Use a separate test for intentionally invalid
setups that temporarily exceed the active limit before a refresh.

`CreateMovieAsync` creates one movie. Here `dataset` selects a **review dataset**.
With only a movie key, the movie starts with zero reviews. Without a movie key,
the fixture creates a minimal movie with no cast or details. The fixture shares
actors, people and lookup records within each test. Each detailed movie gets its
own budget.

### Automatic checks after integration tests

These two attributes work independently on classes that inherit `DatabaseFixture`.
Each test gets its own database. The fixture runs enabled checks before deleting it.
Up to two `DatabaseFixture` instances per test process can use LocalDB at once,
from migration through deletion. Unit tests keep xUnit's normal parallelism.
Multiple connections inside one test share the same slot, so the review concurrency
test can still run two competing writes. The assertion tests capture only expected
xUnit failures. Unexpected SQL errors reach the runner with their original stack traces.

| Attribute | What it checks |
| --- | --- |
| `[CriticalAsserts]` | Business rules across the entire committed test database, including writes that bypassed the service. |
| `[VerifyFixtureData]` | Rows originally saved by the fixture and the cast and reviews returned by the repository. |

Use both for [movie dataset tests](../MovieAPI.Tests/Repositories/MovieDatasetIntegrationTests.cs).
For a test that deliberately adds, deletes or edits reviews, use only
`[CriticalAsserts]` and assert the intended changes in the test.

```csharp
[CriticalAsserts]
[VerifyFixtureData]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class MovieDatasetIntegrationTests : DatabaseFixture
```

Keep fixture verification on the class. Put `[SkipNameFor]` only on the test
that intentionally renames a person. Use the stable key from `Persons.txt`.

```csharp
[CriticalAsserts]
[VerifyFixtureData]
public class PersonRenameTests : DatabaseFixture
{
    [Fact]
    [SkipNameFor("p01")]
    public async Task CanRenamePerson()
    {
        var person = Assert.Single(await CreateReviewersAsync(count: 1));
        person.Name = "Bob";
        await Db.SaveChangesAsync();

        await using var readDb = CreateContext();
        var saved = await readDb.Set<Person>().FindAsync(person.Id);
        Assert.Equal("Bob", saved!.Name);
    }
}
```

Only the first and last names of `p01` may change in this method. Other tests
in the class still check every name. On a theory the exception applies to all
rows of that theory. Assert the intended new name in the test.
The [fixture checks](../MovieAPI.Tests/Fixtures/VerifyFixtureData.cs)
still verify the person's ID, birth date, relationships, other people and review
contents. Both actor and reviewer projections must show the current stored name.
An unknown person key fails setup.

The [business rule query](../MovieAPI.Tests/Fixtures/Sql/BusinessRuleViolations.sql)
checks final data for BR-001 through BR-008 and BR-011, plus the SQL Server delete
protections for BR-009 and BR-010. [CriticalAsserts](../MovieAPI.Tests/Fixtures/CriticalAsserts.cs)
also checks stored viewing countries against the supported regions for BR-012.
A final check cannot prove which operations were attempted
or rolled back. Keep the dedicated boundary and rejection tests. The `Priority`
trait controls test filtering independently of both checks.

### LocalDB and review fixtures

`DatabaseBusinessRuleTests` checks the EF Core model offline.
`ReviewLimitIntegrationTests` uses SQL Server LocalDB on Windows. Each test creates
a temporary database on `(localdb)\MSSQLLocalDB`, applies the migrations, writes
directly to SQL Server and deletes its own database afterward. The tests never
use the API database. The full suite and the Critical group include these tests.

The [database fixture](../MovieAPI.Tests/Fixtures/DatabaseFixture.cs) manages the
database lifetime. Define each person once in
[Persons.txt](../MovieAPI.Tests/Fixtures/Data/Persons.txt).

```text
PersonKey | Name | LastName
p02       | Alex | Rivera
p01       | Hana | Ito
```

Give every review its own key in [Reviews.txt](../MovieAPI.Tests/Fixtures/Data/Reviews.txt).

```text
ReviewKey | Rating | Comment
r01       | 5      | Great soundtrack.
r02       | 4      | "Great cast | slow start"
```

Choose the combinations for bulk generation in
[ReviewPairs.txt](../MovieAPI.Tests/Fixtures/Data/ReviewPairs.txt).
Each row creates one review in the named dataset. Add a dataset by giving its
rows a new name. The same review can have a different author in another dataset.

```text
Dataset      | ReviewKey | PersonKey
Default      | r01       | p01
Default      | r02       | p02
MixedRatings | r03       | p04
MixedRatings | r07       | p06
MixedRatings | r10       | p03
```

People and reviews have unique, case-insensitive keys. SQL Server generates its own numeric IDs.
Dataset names are case-insensitive. Choose a dataset to use all its pairs, or specify
a count to take the first pairs sorted by review key, then person key within that dataset.
An unknown dataset or a count larger than the selected dataset fails during setup.
Reordering any file is safe.
Use zero-padded keys such as `r01` to keep them in numerical order.
Use ratings 1–5 for ordinary reviews. Quote a comment that contains a pipe.
The [fixture reader](../MovieAPI.Tests/Fixtures/FixtureReader.cs) matches headers
to record parameters by name, ignoring case and column order.
[FixtureRows.cs](../MovieAPI.Tests/Fixtures/FixtureRows.cs) defines the records.
[MovieFixtures](../MovieAPI.Tests/Fixtures/MovieFixtures.cs) combines samples in memory.
`DatabaseFixture` saves them in the current test's database.

For an HTTP test, `new MovieFixtures().CreateReviews("IslandCast")` supplies 13 reviews
by Liv Ek and Nils Vik in memory. The [movie lifecycle test](../MovieAPI.Tests/Endpoints/MovieLifecycleTests.cs)
creates both actors through the API, looks up their person IDs via `GET /api/v2/persons`,
then posts 11 reviews and later two more to `/api/v2/movies/{movieId}/reviews`.
It checks each hidden review by ID. The API returns `REVIEW_ARCHIVED` for a review
that can return and `REVIEW_NOT_FOUND` after permanent deletion.

```csharp
var mixed = await CreateMovieAsync(dataset: "MixedRatings");
var smaller = await CreateMovieAsync(dataset: "MixedRatings", reviewCount: 2);
var movie = await CreateMovieAsync(reviewCount: 9); // Uses Default.
var tenth = await PrepareReviewAsync(reviewKey: "r10", personKey: "p02");
await Db.InsertReviewAsync(movie.Id, tenth);
```

`CreateReviewersAsync` creates people without any movies or reviews. It is optional.
`CreateMovieAsync` saves the requested reviews and their authors, reusing existing people.
`PrepareReviewAsync` saves the author if needed and leaves the review for the test to insert.
Pass both keys to choose any combination, even one absent from the pairs file.
Omit `personKey` when the review has exactly one distinct reviewer in the selected dataset.
For example, `PrepareReviewAsync("r10", dataset: "MixedRatings")` uses that dataset's reviewer.
The review limit tests need at least 11 pairs in `Default`, with one reviewer each for
`r10` and `r11`. The current `Default` contains 12 pairs. Use 10 or fewer to start within the default
active limit, or refresh through the unit of work to exercise archiving.
[ReviewQueries](../MovieAPI.Tests/Fixtures/ReviewQueries.cs)
binds parameters to the [SQL files](../MovieAPI.Tests/Fixtures/Sql/Reviews).
These commands bypass the service and repository. Use `Db.CountReviewsAsync(movie.Id)`
to check the stored count after a direct write. The original `movie.Reviews` collection
still reflects the setup data.

```powershell
dotnet test MovieAPI.Tests --filter "Category=Integration"
dotnet test MovieAPI.Tests --filter "Category!=Integration"
```
