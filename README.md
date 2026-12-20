# Movie API

## A note about this project

I built this movie API as a school assignment to learn C#, .NET and Clean
Architecture. Our teacher left the assignment fairly open. Part of the
challenge was deciding how to interpret the requirements and what they
should look like in a working API.

I had a lot of fun with it. My school allows AI assistance, and even with
that help, I found the work challenging.

When I worked in QA, I kept seeing words in square brackets above methods
and wondering what they actually did. This project finally gave me time
to dig into C# attributes and write one of my own. The
[service interceptor](MovieAPI.Services/ServiceInterceptor.cs) looks for
[`[UnitOfWork]`](MovieAPI.Contracts/Services/UnitOfWorkAttribute.cs) to
decide which calls to run in a transaction.

I also tried out an idea I’ve been developing that I call [Frontier](Frontiers.md).
The idea here is to use what changed in a save to work out which business
rules need checking. I got it working. Whether it helps enough to justify
the extra complexity is still an open question for me. I’d love to build
the same API a few different ways and run the same tests against each
version to see how they compare. I’ve only had time to build this one so far.

I doubt this is the best way to build a movie API. It’s my best attempt so
far at dividing up the responsibilities in a way that makes sense to me.
I’d love to hear what you think. What did I miss? What’s likely to break?
And what would you keep?

## API overview

A .NET 10 Web API for movies, actors, genres, reviews and reports. The v2 API supports reads and writes. The v3 example exposes a compact, read-only movie lookup.

See the [JWT lab walkthrough](JWT-Assignment.md) for local login or run the [separate issuer and key rotation demo](Authentication/KeyRotation.md) with three API processes.

[Compare the three frontiers](Frontiers.md) to see how validation, authorization and key rotation decide what work remains.

## Run locally

Use the .NET 10 SDK and SQL Server. The checked-in configuration uses Windows LocalDB. Run the commands from the repository root.

1. Open [MovieAPI.slnx](MovieAPI/MovieAPI.slnx) or run `dotnet build MovieAPI/MovieAPI.slnx`.
2. [Set the JWT development key](JWT-Assignment.md#development-key) once per machine. Check `ConnectionStrings:MovieContext` in [appsettings.json](MovieAPI/appsettings.json). To use another development database, set `ConnectionStrings__MovieContext` in the launch environment. Development startup adds sample data and starts the review worker.
3. [Apply the existing migrations](Database-Migrations-Guide.md#apply-existing-migrations) before starting the API. Startup expects the schema to exist.
4. Run `dotnet run --project MovieAPI/MovieAPI.Exercise5.csproj --launch-profile https`.
5. Open [Swagger UI](https://localhost:7262/swagger/) or try [MovieAPI.http](MovieAPI/MovieAPI.http). Start with `GET /api/v2/movies` and use an ID from the result for the other requests.

In Development, the API serves the [business rules and test plan](https://localhost:7262/docs/business-rules) and the [v2](https://localhost:7262/openapi/v2.json) and [v3](https://localhost:7262/openapi/v3.json) OpenAPI documents. The build generates the guide from XML, source code and test annotations.

### Read application logs

MovieAPI writes [structured events](MovieAPI.Contracts/Diagnostics/OperationLog.cs) through `ILogger`. The console displays UTC time and the log level on each line. A future file provider can read the fields directly without parsing the console text. Framework and EF Core messages keep their own formats.

| Field | Meaning |
|---|---|
| `TimestampUtc` | ISO 8601 time when the application recorded the event. |
| `Title` | Short description for display. |
| `Category` | `Controller`, `Transaction` or `Worker`. The existing logger names still control filtering. |
| `SourceClass`, `Operation` | Class and action or phase name. Group timings by these fields. |
| `Outcome` | Result of this event, such as `Succeeded`, `Rejected`, `Committed`, `RolledBack` or `Failed`. |
| `ElapsedMs` | Numeric duration in milliseconds, or null for events without a timer. Subtract it from the event timestamp to estimate the start time. |
| `TraceId` | Connects events from the same HTTP request or scheduled run, including retries. |

The logging provider also receives the severity and event ID (1000 for controllers, 2000 for transactions and 3000 for worker errors). HTTP events include `Method`, `Path` and `StatusCode`. Transaction events include `TransactionId` and `Attempt`. For transaction duration, filter on `Operation = Attempt`. Adding the phases to the total would count the same time twice.

### Time controller actions

Put `[LogTime]` on a controller to time all its actions, or on selected actions for narrower coverage. Use `[LogTime("Lookup")]` on an action to override its name. The [MVC filter](MovieApi.Presentation/Controllers/ControllerTimingFilter.cs) records one event per marked action, with the HTTP method, path, action result status and elapsed milliseconds. Timing excludes response serialization. The filter omits query strings and request bodies.

Successful writes log at `Information`. Reads, rejected writes and empty movie patches log at `Debug`. To adjust controller logging independently from transaction timing, change `MovieAPI.Presentation.Controllers` under `Logging.LogLevel`.

### Trace a transaction

In Development, submit a write and follow its trace ID in the console. Each completed phase reports elapsed milliseconds. Each retry gets a separate transaction ID and an attempt total that excludes the wait between attempts.

The [transaction interceptor](MovieAPI.Data/Transactions/TransactionLogInterceptor.cs) reads `[LogTime]` on [ISaveSteps](MovieAPI.Data/Repositories/UnitOfWork.cs) and [ITransactionSteps](MovieAPI.Data/Transactions/TransactionAttempt.cs). To time another step, mark its `Task` or `Task<T>` declaration on the interface and call it through `steps`. A direct call to a private helper bypasses the proxy.

```csharp
[LogTime]
Task<int> FlushAsync();

[LogTime("Validation")]
Task<(TrackedChanges Changes, ValidationPlan Plan, ReviewRefreshPlan Reviews)> ValidatePendingChangesAsync();
```

By default, the category uses the method name with the `Async` suffix removed. An explicit name keeps the category stable if you rename the method. The available phases are `Begin`, `Validation`, `Flush`, `PostSave`, `Commit` and `Rollback`. The `Attempt` total also covers failures and cleanup.

To see only flush timings for transactions, use these entries under `Logging.LogLevel` in [appsettings.Development.json](MovieAPI/appsettings.Development.json) and keep the other categories unchanged.

```json
"MovieAPI.Data.Transactions": "Warning",
"MovieAPI.Data.Transactions.Flush": "Debug"
```

To restore the full flow, set `MovieAPI.Data.Transactions` to `Debug` and remove the phase override.

## Find your way around

Open the [project map](MovieAPI/Documentation/project-map.html) to explore the solution by keyword.
The [development version](https://localhost:7262/docs/project-map.html) is also linked from Swagger.

Start with [How to add a business rule](MovieAPI/Documentation/add-business-rule.html).
Open the HTML file locally or use the [developer guides in Swagger](https://localhost:7262/docs/add-business-rule.html)
while the API runs in Development. The [guide index](MovieAPI/ReadMe.md#developer-walkthroughs)
links each walkthrough to its source files.

| Task | Start here |
|---|---|
| Follow a write from HTTP to SQL Server | [Architecture](MovieAPI/ReadMe.md#architecture) and the [PATCH sequence](MovieAPI/Documentation/write-path.svg) |
| Decide what a validator can share across requests | [Validator lifetimes](MovieAPI/ReadMe.md#validator-lifetimes) and [limits on business rules](MovieAPI/ReadMe.md#keeping-business-rules-general) |
| Change an input check | [Standard validation](MovieAPI/ReadMe.md#standard-validation) and [validation tests](MovieAPI.Tests/Validation/ValidationServiceTests.cs) |
| Trace an invalid write or conflict | [Handling validation errors](MovieAPI/ReadMe.md#handling-validation-errors) |
| Change a rule or a configured limit | [Rule owners](MovieAPI/ReadMe.md#where-to-change-a-business-rule) and [review visibility](MovieAPI/ReadMe.md#how-review-visibility-works) |
| Compare versions and response models | [Routes](MovieAPI/ReadMe.md#routes) and [response names](MovieAPI/ReadMe.md#response-names) |
| Change a procedure or the schema | [Migration guide](Database-Migrations-Guide.md) |
| Maintain the generated guide | [Business rules](MovieAPI/ReadMe.md#business-rules) |
| Choose a test, fixture or dataset | [Testing guide](MovieAPI/ReadMe.md#finding-tests) |
| Read my reflection on Exercise 5 | [Reflection](#reflection-on-exercise-5) |

## How two requests share singleton validators

Follow either movie down its own column. Each request tracks its edits separately.
Both pass their own facts into the same two validators. Neither validator keeps
the movie or the result after the call.

![Two requests use separate units of work and change trackers, then call the same two singleton validators.](MovieAPI/Documentation/validator-lifetimes.svg)

[Editable Mermaid source](MovieAPI/Documentation/validator-lifetimes.mmd) · [Lifetimes and design limits](MovieAPI/ReadMe.md#validator-lifetimes)

## Run tests

Run both [movie workflows](MovieAPI.Tests/Endpoints/MovieLifecycleTests.cs) on Windows
with LocalDB. Each test starts the API in a test host and creates and removes its own database.

- **The Tide Clock** adds details, two actors and two reviews, checks the rating report,
  then verifies edits and deletions.
- **The Vanishing Island** uses the `IslandCast` [review pairs](MovieAPI.Tests/Fixtures/Data/ReviewPairs.txt)
  and [review text and ratings](MovieAPI.Tests/Fixtures/Data/Reviews.txt). The test creates
  two actors through the API and posts their first 11 reviews for the movie.
  Switching to Documentary leaves the newest ten visible. Moving the release year
  back 21 years reduces that to five. Deleting a visible review brings back the
  newest archived one. The test restores the original year, adds two reviews,
  then deletes one active review followed by five more. All six remaining reviews
  are now visible.

```powershell
dotnet test MovieAPI.Tests -c Release --filter "FullyQualifiedName~MovieLifecycleTests"
```

To run just the review archiving workflow through the v2 HTTP endpoints, use

```powershell
dotnet test MovieAPI.Tests -c Release --filter "FullyQualifiedName~MovieAPI.Tests.Endpoints.MovieLifecycleTests.CastReviewsOwnMovie"
```

The full suite creates and removes isolated SQL Server LocalDB databases on Windows. The second command selects tests outside the integration category.

```powershell
dotnet test MovieAPI/MovieAPI.slnx -c Release
dotnet test MovieAPI.Tests --filter "Category!=Integration"
```

## Reflection on Exercise 5

### How did this differ from earlier exercises?

In Exercise 3, I could follow a request from the controller straight to the database.
When I split the API into layers, I had to think more carefully about what each part
of the application needed to know.

One thing that made this click for me was Swagger. At one point, while flattening
`MovieDTO`, I noticed that the example request for a simple movie update included
a list of actors. All I wanted to do was update the movie itself. With a separate
`MovieUpdateDTO`, I can show exactly what a client can send in a PUT request.
The GET response can still include the cast. Swagger makes those decisions visible
in the documentation it generates.

### What are the advantages of a layered architecture?

I had a lot of fun building the [change frontier](MovieAPI/Documentation/change-frontier.html)
and the [service interceptor](MovieAPI.Services/ServiceInterceptor.cs). They got me
thinking about entropy in a codebase. As I add features, it’s easy for the details
of how things work to spread into more and more places. Sometimes I can make
everyday work easier by giving the complicated parts a place of their own.

For example, the frontier collects what changed in a save, so when I’m working
on a cast rule I can think in terms of actors added and removed. The interceptor
routes marked methods to [ServiceTransaction](MovieAPI.Services/ServiceTransaction.cs).
It decides when to ask the unit of work to save, so I don’t have to make that
decision in every service method.

What surprised me was how much time I spent thinking about database calls and
conflicts. Do I really need another trip to the database? If I use a value I
just read, what happens if another request changes it before I save?

Even “a documentary can have at most ten actors” got complicated. Say it has
nine and two requests come in at the same time, each adding a different actor.
If both read nine and decide there’s room, I could end up with eleven. That’s
why I wrapped the checks and the write in one transaction. When assigning an
actor, I also lock the movie row so the second request waits for the first
to finish. I even wrote a [test for that last spot](MovieAPI.Tests/BusinessRules/ConfiguredLimitIntegrationTests.cs)
to check that one request succeeds and the other gets a conflict.

There’s a learning curve, and I can see how all these abstractions might make
the project harder to follow at first. What I like about them is how they
divide up the responsibilities. At least for me, knowing which part does what
makes it easier to see how the whole application fits together.

For example, I don’t have to remember every business rule to follow what
happens when I add an actor to a movie. I just need to know where to look.
The [business rule validator](MovieAPI.Services/BusinessRules/BusinessRuleValidator.cs)
gives me an overview of the checks. If I want to see exactly how the cast
limit works, I can follow it from there to
[`ActorRules`](MovieAPI.Services/BusinessRules/ActorRules.cs).

### How would I use this in a real project?

I’d start by looking for decisions that several parts of the application need
to make. In this API, both the movie endpoint and the background worker need
to know how many reviews can stay visible for each movie. They use the same rule in
[`ReviewRules.GetReviewLimit`](MovieAPI.Services/BusinessRules/ReviewRules.cs).
If we decided to apply the lower limit in the year a movie turns 20 instead
of 21, I’d change that comparison in one place and test both sides of the
age limit. That’s where separating responsibilities pays off for me.
