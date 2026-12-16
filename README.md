# Movie API

A .NET 10 Web API for movies, actors, genres, reviews and reports. The v2 API supports reads and writes. The v3 example exposes a compact, read-only movie lookup.

## Run locally

Use the .NET 10 SDK and SQL Server. The checked-in configuration uses Windows LocalDB. Run the commands from the repository root.

1. Open [MovieAPI.slnx](MovieAPI/MovieAPI.slnx) or run `dotnet build MovieAPI/MovieAPI.slnx`.
2. Check `ConnectionStrings:MovieContext` in [appsettings.json](MovieAPI/appsettings.json). To use another development database, set `ConnectionStrings__MovieContext` in the launch environment. Development startup adds sample data and starts the review worker.
3. [Apply the existing migrations](Database-Migrations-Guide.md#apply-existing-migrations) before starting the API. Startup expects the schema to exist.
4. Run `dotnet run --project MovieAPI/MovieAPI.Exercise5.csproj --launch-profile https`.
5. Open [Swagger UI](https://localhost:7262/swagger/) or try [MovieAPI.http](MovieAPI/MovieAPI.http). Start with `GET /api/v2/movies` and use an ID from the result for the other requests.

In Development, the API serves the [business rules and test plan](https://localhost:7262/docs/business-rules) and the [v2](https://localhost:7262/openapi/v2.json) and [v3](https://localhost:7262/openapi/v3.json) OpenAPI documents. The build generates the guide from XML, source code and test annotations.

## Find your way around

Start with [How to add a business rule](MovieAPI/Documentation/add-business-rule.html).
Open the HTML file locally or use the [developer guides in Swagger](https://localhost:7262/docs/add-business-rule.html)
while the API runs in Development. The [guide index](MovieAPI/ReadMe.md#developer-walkthroughs)
links each walkthrough to its source files.

| Task | Start here |
|---|---|
| Follow a write from HTTP to SQL Server | [Architecture](MovieAPI/ReadMe.md#architecture) and the [PATCH sequence](MovieAPI/Documentation/write-path.svg) |
| Change an input check | [Standard validation](MovieAPI/ReadMe.md#standard-validation) and [validation tests](MovieAPI.Tests/Validation/ValidationServiceTests.cs) |
| Trace an invalid write or conflict | [Handling validation errors](MovieAPI/ReadMe.md#handling-validation-errors) |
| Change a rule or a configured limit | [Rule owners](MovieAPI/ReadMe.md#where-to-change-a-business-rule) and [review visibility](MovieAPI/ReadMe.md#how-review-visibility-works) |
| Compare versions and response models | [Routes](MovieAPI/ReadMe.md#routes) and [response names](MovieAPI/ReadMe.md#response-names) |
| Change a procedure or the schema | [Migration guide](Database-Migrations-Guide.md) |
| Maintain the generated guide | [Business rules](MovieAPI/ReadMe.md#business-rules) |
| Choose a test, fixture or dataset | [Testing guide](MovieAPI/ReadMe.md#finding-tests) |

## Run tests

To try the [complete movie workflow](MovieAPI.Tests/Endpoints/MovieLifecycleTests.cs),
run this test on Windows with LocalDB. It starts the API in a test host, creates a movie,
adds details, two actors and two reviews, checks the rating report, and verifies edits
and deletions. The fixture creates and removes its own database.

```powershell
dotnet test MovieAPI.Tests -c Release --filter "FullyQualifiedName~MovieLifecycleTests"
```

The full suite creates and removes isolated SQL Server LocalDB databases on Windows. The second command selects tests outside the integration category.

```powershell
dotnet test MovieAPI/MovieAPI.slnx -c Release
dotnet test MovieAPI.Tests --filter "Category!=Integration"
```
