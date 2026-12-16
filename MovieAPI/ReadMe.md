# Movie API

For database changes, follow the [Database Migrations Guide](../Database-Migrations-Guide.md).

The guide uses the current project structure: migrations live in `MovieAPI.Data`, and `MovieAPI.Exercise5` is the startup project.

## Architecture

| Project | Responsibility | Project dependencies |
|---|---|---|
| MovieAPI.Core | Domain models, settings and basic entity invariants | None |
| MovieAPI.Contracts | Application models, service and repository interfaces, validation inputs and results | Core |
| MovieAPI.Services | Use cases, business policies and transaction coordination | Contracts, Core |
| MovieAPI.Data | EF Core mapping, queries, migrations and transactions | Contracts, Core |
| MovieApi.Presentation | Controllers, JSON Patch conversion, versioned responses and HTTP errors | Contracts, Core |
| MovieAPI.Exercise5 | Application startup, dependency injection, scheduled work and OpenAPI | Composes the application |

For a movie PATCH, [MoviePatchMapper](../MovieApi.Presentation/MoviePatchMapper.cs)
converts the submitted operations to typed replacements. [MovieService](../MovieAPI.Services/MovieService.cs)
applies them to a copy and resolves references. The repository receives only the fields
available through [IMovieWrite](../MovieAPI.Contracts/Repositories/WriteModels.cs).

## Where to change a business rule

Start in [Services/BusinessRules](../MovieAPI.Services/BusinessRules).
[BusinessRuleValidator](../MovieAPI.Services/BusinessRules/BusinessRuleValidator.cs)
checks one save using the facts supplied by Data. The API registers it through
[IBusinessRuleValidator](../MovieAPI.Contracts/BusinessRules/IBusinessRuleValidator.cs).

| Rule | Owner in Services |
|---|---|
| BR-001 and BR-004 | [MovieRules](../MovieAPI.Services/BusinessRules/MovieRules.cs) checks title uniqueness and movie details. |
| BR-002, BR-005 and BR-009 | [ActorRules](../MovieAPI.Services/BusinessRules/ActorRules.cs) checks credits, cast limits and deletion. |
| BR-003 | [ReviewRules](../MovieAPI.Services/BusinessRules/ReviewRules.cs) calculates limits, selects movies to refresh and protects transfers and reactivations. |
| BR-006, BR-007 and BR-008 | [BudgetRules](../MovieAPI.Services/BusinessRules/BudgetRules.cs) checks budget ownership, precision and limits. |
| BR-010 and BR-011 | [GenreRules](../MovieAPI.Services/BusinessRules/GenreRules.cs) checks genre identity and deletion. The validator also checks stored references. |

[PendingChangesReader](../MovieAPI.Data/Repositories/PendingChangesReader.cs)
combines tracked edits with stored rows. It passes only written fields and plain values to Services.
The unit of work validates those values, locks the affected movies and saves inside one transaction.
After SQL assigns the keys, the unit of work applies the refresh plan. SQL Server ranks reviews by
creation time and ID and updates archive timestamps in bulk. Services checks the result before commit.
A failed check rolls back both the edits and the refresh.

To change a limit or a conflict decision, start with a test against the validator using
[PendingChanges](../MovieAPI.Contracts/BusinessRules/PendingChanges.cs). To change how Data finds affected
rows or locks them, add a LocalDB integration test as well.

[Architecture tests](../MovieAPI.Tests/MetaTests/ArchitectureTests.cs) check the compiled
dependencies and repository write signatures. Run them from the repository root with
`dotnet test MovieAPI.Tests --filter FullyQualifiedName~ArchitectureTests`.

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

In Development, open [Swagger UI](https://localhost:7262/swagger/) using the HTTPS
launch profile. In v2, expand **How a movie PATCH works** to see how the interceptor,
unit of work and validator handle a successful write or a rollback. Both versions link to
the [sequence diagram and walkthrough](https://localhost:7262/docs/business-rules#write-path)
and the [business rules and test plan](https://localhost:7262/docs/business-rules).
Expand **How the background service and unit of work share review refresh** in v2
to compare immediate and scheduled updates. Both versions link to the
[review refresh walkthrough](https://localhost:7262/docs/business-rules#review-refresh).
The v2 document also links directly to [Report calculations](https://localhost:7262/docs/business-rules#reports).

The guide covers [field limits](https://localhost:7262/docs/business-rules#fields),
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

The [PATCH sequence](Documentation/write-path.mmd) and
[review refresh flowchart](Documentation/review-refresh.mmd) use pre-rendered SVGs
so Swagger works offline. After editing a diagram, regenerate its SVG from this
directory with Mermaid CLI and commit both files together.

```sh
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

1. Copy a `<businessRule>` entry in the XML file and give it a unique ID.
   List the layers in `enforcedBy` and the relevant methods or constraints in `source`.
   Describe the steps in `<implementation>` and explain the choice of layers and
   trade-offs in `<enforcementRationale>`.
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

3. Use that ID around each implementation block, as in `ReviewRules.Plan`.

```csharp
// BR-003 start
// A limit change affects all movies. A year change affects the edited movie.
var plan = new ReviewRefreshPlan { AllMovies = changes.ReviewLimitsChanged };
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

The folders in [MovieAPI.Tests](../MovieAPI.Tests) group tests by what they check.
Start with [MetaTests](../MovieAPI.Tests/MetaTests) when you change the testing
infrastructure itself.

| Folder | What belongs here |
| --- | --- |
| [MetaTests](../MovieAPI.Tests/MetaTests) | Tests of rule coverage, automatic assertions, fixture parsing and data generation |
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
protections for BR-009 and BR-010. A final check cannot prove which operations were attempted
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
