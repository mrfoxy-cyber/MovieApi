# Movie API

For database changes, follow the [Database Migrations Guide](../Database-Migrations-Guide.md).

The guide uses the current project structure: migrations live in `MovieAPI.Data`, and `MovieAPI.Exercise5` is the startup project.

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
| Movies (v2) | `MovieCreateDTO` | `MovieUpdateDTO` | `MovieDTO` |
| Reviews | `ReviewCreateDTO` | — | `ReviewDTO` |

Relationship IDs such as `genreId` and `reviewerId` identify existing records.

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

Edit [BusinessRules.xml](../MovieAPI.Core/Documentation/BusinessRules.xml) for
the original requirement, interpretation, enforcement rationale and scope, strategy and test scenarios grouped by type.
Building the API produces a [browsable test plan](bin/Debug/net10.0/BusinessRules.html)
and a [developer guide with code and test links](bin/Debug/net10.0/BusinessRules.md)
beside the assembly. Release builds use the corresponding Release directory.

In Development, open [Swagger UI](https://localhost:7262/swagger/) using the
HTTPS launch profile and follow **Business rules and test plan** in either API version.
Link to a rule such as [BR-001](https://localhost:7262/docs/business-rules#BR-001)
or a single scenario such as [BR-001-T02](https://localhost:7262/docs/business-rules#BR-001-T02).
Expand a scenario to see its methods, priorities and source locations. The page shows
which tests are tagged. Run xUnit for the results.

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

1. Copy a `<businessRule>` entry in the XML file and give it a unique ID.
   List the layers in `enforcedBy` and the relevant methods or constraints in `source`.
   Include one `<enforcementRationale>` explaining why those layers enforce the rule.
   Use `<enforcementScope>` to describe which writes and databases the guarantee covers
   and where it ends. Keep assumptions
   about future requirements in `<assumption>`.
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

3. Use that ID around each implementation block, as in `BusinessRuleValidator.PrepareReviewRefreshAsync`.

```csharp
// BR-003 start
// Collect the movies to refresh before EF accepts the changes.
var refresh = await PrepareReviewRefreshAsync(changes);
// BR-003 finish
```

Use one marker per line. Notes are optional and can repeat inside a block.
Use separate blocks for separate checks, even when they share an ID. Do not nest blocks.
For SQL files use `-- BR-003 start`, `-- BR-003 notes: ...` and `-- BR-003 finish`.
The guide reads current source files and excludes historical migrations and rollback scripts.

4. Link the tests with the traits below. The build reads the test source and
   [page template](../tools/BusinessRules.xslt) automatically.

## Finding tests

The folders in [MovieAPI.Tests](../MovieAPI.Tests) group tests by what they check.
Start with [MetaTests](../MovieAPI.Tests/MetaTests) when you change the testing
infrastructure itself.

| Folder | What belongs here |
| --- | --- |
| [MetaTests](../MovieAPI.Tests/MetaTests) | Tests of rule coverage, automatic assertions, fixture parsing and data generation |
| [BusinessRules](../MovieAPI.Tests/BusinessRules) | Movie rules, database constraints and direct SQL attempts to bypass the review limit |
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

Run all three groups or just the automatic assertion tests from the solution directory.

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
`BusinessRule` and `TestCase` traits. Run these commands from the solution directory.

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
setups such as 11 reviews.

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
protections for BR-009 and BR-010. A final check cannot prove which operations were attempted
or rolled back. Keep the dedicated boundary and rejection tests. The `Priority`
trait controls test filtering independently of both checks.

### Text field lengths

The API, unit of work and SQL Server use the same maximum lengths. Values are
measured in UTF-16 code units, as in C# `string.Length`. A request exceeding a
limit returns HTTP 400 with a field error. The API does not shorten the value.

| Field | Maximum |
|---|---:|
| Movie title | 450 |
| Country, genre and language (each) | 100 |
| Synopsis | 5,000 |
| Review comment | 2,000 |
| First and last names (each) | 100 |
| Stage name | 200 |
| Currency code | 3 |

[MovieMetadata](../MovieAPI.Core/Models/MovieMetadata.cs) defines title and country
limits. [TextLimits](../MovieAPI.Core/Models/TextLimits.cs) defines the others.
The unit of work reads each limit from EF Core. SQL Server stores the synopsis as
`nvarchar(max)` with a 10,000-byte check constraint that includes trailing spaces.

### Changing business limits in SQL Server

The `ConfigureBusinessRuleLimits` migration creates one row in `dbo.BusinessRuleSettings`.
The API reads the settings in the transaction that checks the relevant rule. Changing it requires no rebuild or restart.

| Rule | Column | Default | Enforcement |
|---|---|---:|---|
| BR-003 | MaxReviewsPerMovie | 10 | Unit of work and `dbo.RefreshActiveReviews` |
| BR-003 | MaxReviewsPerOlderMovie | 5 | Unit of work and `dbo.RefreshActiveReviews` |
| BR-003 | OlderMovieAgeThreshold | 20 years | Unit of work and API notices |
| BR-003 | ReviewRefreshIntervalMinutes | 10 minutes | Hosted review refresh service |
| BR-003 | AutomaticReviewRefreshEnabled | 1 (on) | Hosted review refresh service |
| BR-005 | MaxActorsPerDocumentary | 10 | Unit of work |
| BR-006 | MaxDocumentaryBudget | 1,000,000 | Unit of work |
| BR-008 | MinMovieBudget | 0 | Unit of work and SQL Server (51008) |

Movie age is the current UTC year minus the release year. At exactly
`OlderMovieAgeThreshold` the general limit still applies. Above that age
the older movie limit applies independently. For example, 10 and 20 allow
10 active reviews on recent movies and 20 on older movies. The threshold must be nonnegative and
the refresh interval must be a positive number of minutes.

#### Scheduled review refresh

The [background service](../MovieAPI/BackgroundServices/ReviewRefreshService.cs)
calls `IUnitOfwork.RunScheduledReviewRefreshAsync()` at startup and every 10 minutes by
default while the API runs. This catches movies crossing the age threshold
at the start of a new UTC year. A stopped API catches up on the next start.
Each API instance runs its own schedule. Repeating the same refresh preserves
archive times for reviews that stay archived.

The unit of work reads settings once inside the transaction. It uses that row
to check whether to refresh, calculate movie limits and return the next interval.
The worker waits the full `ReviewRefreshIntervalMinutes`, even when
`AutomaticReviewRefreshEnabled` is 0. Changes to the interval or enable switch
take effect on the next wake-up or API restart. For example, shortening a 30-day
interval does not interrupt a wait already in progress.

If a run fails, the service retries after the last interval returned by the unit of work.
If the first run fails, it retries after 10 minutes. Unit of work saves
still apply review limits immediately while the schedule is paused.

For a fixed 30-day interval, use 43,200 minutes. Set it back to 10 for the
exercise.

```sql
UPDATE dbo.BusinessRuleSettings
SET ReviewRefreshIntervalMinutes = 43200
WHERE Id = 1;
```

#### Active reviews and archived ratings

The [review procedure](../MovieAPI.Data/Sql/Procedures/RefreshActiveReviews.sql)
keeps the newest reviews active up to the configured limit. It ranks every
retained review for each movie by `CreatedAtUtc`, using the higher ID for
ties and placing undated rows last. It sets `ArchivedAtUtc` when a review
leaves the active list and clears the timestamp when it returns. Reviews
that stay archived keep their original archive time.

The [unit of work](../MovieAPI.Data/Repositories/UnitOfWork.cs) runs the following steps in one transaction.

1. `BeforeSaveAsync` validates the pending changes and collects affected movie IDs.
   Review inserts, deletes, transfers and release-year edits affect individual movies.
   Changing either review limit or the age threshold requests a full refresh.
2. EF saves the changes and assigns IDs to new movies and reviews.
3. If reviews need refreshing, `AfterSaveAsync` uses the transaction's settings.
   When the save changes settings, the next lookup reads the complete saved row.
   [ReviewRefresh](../MovieAPI.Data/Repositories/ReviewRefresh.cs) calls
   [GetReviewLimit](../MovieAPI.Core/Models/BusinessRuleSettings.cs) for each
   saved movie year and passes the limits to SQL in one batch.
4. The unit of work rejects transfers and manual reactivations that would displace
   active reviews. A failure rolls back the edit and the archive changes together.
   Otherwise the transaction commits.

The scheduled job uses the same calculation and procedure for all movies with reviews.

For example, correcting a release year can lower the limit from 10 to 5.
With 8 active reviews the correction archives 3. The next POST returns 201,
archives 1 more and leaves 5 active. PUT reports the change in
`X-Review-Limit-Notice`. PATCH returns `reviewLimitNotice` and the updated
active reviews. Deleting the new review brings back the newest archived one.
Correcting the year back or raising the limit can restore several reviews.
Deleting an archived review removes its rating without opening an active slot.

Direct SQL and direct `DbContext.SaveChangesAsync()` calls bypass the review policy.
A movie can also cross the age threshold without a write. GET can show an over-limit
notice until the next refresh. To reconcile immediately from the application, call
`await unitOfWork.RefreshActiveReviewsAsync();` in a fresh scope. If scheduling is off,
a direct edit can persist until an explicit refresh or a relevant unit of work save.

The procedure accepts explicit limits as a JSON batch. It never reads settings or movie years.
For example, the following SQL applies the supplied limits directly.

```sql
EXEC dbo.RefreshActiveReviews @Limits = N'[{"MovieId":12,"ActiveLimit":10},{"MovieId":42,"ActiveLimit":5}]';
```

EF migrations load the SQL files as embedded resources from `MovieAPI.Data`.
The `MoveReviewPolicyToUnitOfWork` migration upgrades directly from `ArchiveOldestReviews`.
It refreshes existing movies once. Rollback restores the previous trigger definitions.

Review lists, pagination totals, lookups and nested movie reviews show
only active rows. Reports use **all retained ratings** for averages, counts
and rankings. A movie can therefore report 11 ratings and show 10 reviews.
An explicit DELETE by ID permanently removes an active or archived review
and its rating.

#### Database checks for settings and budgets

The [settings trigger](../MovieAPI.Data/Sql/Triggers/TR_BusinessRuleSettings.sql)
checks that the settings row still exists. When the minimum budget is set,
it calls [ValidateBudgetLimits](../MovieAPI.Data/Sql/Procedures/ValidateBudgetLimits.sql)
to check existing budgets. The [budget trigger](../MovieAPI.Data/Sql/Triggers/TR_Budget_BusinessLimits.sql)
uses the same procedure to check the smallest amount in a batch of budget writes.
Neither trigger changes reviews.

For example, to raise the review limit and the minimum budget together, run

```sql
UPDATE dbo.BusinessRuleSettings
SET MaxReviewsPerMovie = 15, MinMovieBudget = 500
WHERE Id = 1;
```

Counts must be positive. The minimum must be nonnegative and cannot exceed
the documentary maximum. Both budget settings accept four decimal places.
The minimum covers every budget. The documentary maximum applies in every
currency, including newly added currencies. The comparison uses the recorded
amount without currency conversion. Movies can have no budget.

A direct change to a review limit takes effect at the next refresh. SQL Server still rejects
raising the minimum budget above existing amounts, including on direct SQL
writes. Keep the single settings row and use UPDATE to change it.

#### Checking which limits applied

The `TrackBusinessRuleSettingsHistory` migration enables SQL Server system
versioning. The API and triggers read the one active row in
`dbo.BusinessRuleSettings`. When an update succeeds, SQL Server saves the
previous row in `dbo.BusinessRuleSettingsHistory`. This also covers direct SQL
updates. Rolling back an update rolls back its history entry too.

To see the active limits followed by earlier versions, run

```sql
SELECT ValidFromUtc, ValidToUtc, MaxReviewsPerMovie, MaxReviewsPerOlderMovie,
       OlderMovieAgeThreshold, ReviewRefreshIntervalMinutes, AutomaticReviewRefreshEnabled,
       MaxActorsPerDocumentary, MinMovieBudget, MaxDocumentaryBudget
FROM dbo.BusinessRuleSettings FOR SYSTEM_TIME ALL
ORDER BY ValidFromUtc DESC;
```

Each version applies from `ValidFromUtc` up to, but excluding, `ValidToUtc`.
The active version ends in year 9999. The first interval starts when history
tracking was enabled. Earlier edits are unknown. `CreatedAtUtc` still refers
to the original settings row.

To check the limits at a particular UTC time, set `@atUtc` to that time.
For example, this query looks up the limits at the latest dated review.

```sql
DECLARE @atUtc datetime2 = (
    SELECT MAX(CreatedAtUtc) FROM dbo.Review WHERE CreatedAtUtc IS NOT NULL
);
SELECT MaxReviewsPerMovie, MaxReviewsPerOlderMovie, OlderMovieAgeThreshold
FROM dbo.BusinessRuleSettings FOR SYSTEM_TIME AS OF @atUtc
WHERE Id = 1;
```

The query returns no row until a dated review falls inside the tracked period.
History only records settings. A movie can also move to the older movie review
limit because it aged or someone corrected its release year.

Application writes and development seeding use [UnitOfWork.SaveChangesAsync](../MovieAPI.Data/Repositories/UnitOfWork.cs).
It calls `BeforeSaveAsync` inside the transaction. The [validator](../MovieAPI.Data/Repositories/BusinessRuleValidator.cs)
groups entries by entity type in one switch. It checks pending changes together
and locks affected movies before review inserts and deletes. The unit of work
then runs `AfterSaveAsync` before commit.
The [field checks](../MovieAPI.Data/Repositories/BusinessRuleValidator.Fields.cs)
validate inserted and modified fields even when a caller skips the HTTP DTOs.
New movies allow years 1 through 3000. Updates allow years 1 through 9999.
The validator also checks duration, title and country length, required names,
synopsis, budget precision, review ratings and changed foreign keys. A reference
can point to a stored record or a record being created in the same save.
See the [direct save tests](../MovieAPI.Tests/BusinessRules/FieldValidationIntegrationTests.cs).
The [relationship checks](../MovieAPI.Data/Repositories/BusinessRuleValidator.Relationships.cs)
cover titles, cast membership, details, budget ownership and restricted deletions.
The [documentary checks](../MovieAPI.Data/Repositories/BusinessRuleValidator.Documentaries.cs)
combine the final genre, cast, currency and budget.

In [MovieService](../MovieAPI.Services/MovieService.cs), movie POST, metadata PUT and PATCH use
`PrepareMovieAsync` to resolve the genre and fill in language and currency names.
BR-011 requires an existing genre. Clients can supply its ID or name. An unknown
genre returns HTTP 400 with a field error in Problem Details.
PATCH applies all operations to a copy first. When a patch changes only the genre
name, the old ID is cleared so the new name can be resolved. When it supplies
both fields, they must match. PUT and PATCH share `PrepareAndStageUpdateAsync`.

The service interceptor starts a serializable transaction before the first read.
The first request for business settings loads the row. Movie notices, validation
and review refreshes reuse it across nested calls and saves in that transaction.
Saving a settings edit invalidates the row, including when only one field changed.
Commit, rollback and deadlock retries discard it. Reads outside a transaction
always query the current settings. A raw SQL update made inside the same
transaction bypasses this invalidation, so use the unit of work for settings edits
that later operations in that transaction must see.

Standalone saves start their own transaction. Only the full service operation
can retry a deadlock because it can repeat the reads and stage the changes again.
Use the unit of work for application writes. Direct SQL and raw `MovieContext.SaveChanges`
calls bypass the documentary checks. Check existing data before lowering either
documentary limit through SQL.

The API returns HTTP 409 for a full cast or a conflicting
genre rename. Movie validation errors return HTTP 400.
See [configured limit tests](../MovieAPI.Tests/BusinessRules/ConfiguredLimitIntegrationTests.cs).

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
`r10` and `r11`. The current `Default` contains 12 pairs to test rejection by the database.
Use a count of 10 or fewer for successful saves from that dataset.
[ReviewQueries](../MovieAPI.Tests/Fixtures/ReviewQueries.cs)
binds parameters to the [SQL files](../MovieAPI.Tests/Fixtures/Sql/Reviews).
These commands bypass the service and repository. Use `Db.CountReviewsAsync(movie.Id)`
to check the stored count after a direct write. The original `movie.Reviews` collection
still reflects the setup data.

```powershell
dotnet test MovieAPI.Tests --filter "Category=Integration"
dotnet test MovieAPI.Tests --filter "Category!=Integration"
```
