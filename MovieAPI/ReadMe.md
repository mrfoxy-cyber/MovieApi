# Movie API

For database changes, follow the [Database Migrations Guide](../Database-Migrations-Guide.md).

The guide uses the current project structure: migrations live in `MovieAPI.Data`, and `MovieAPI.Exercise5` is the startup project.

## Business rules

Build `MovieAPI.Exercise5` to generate [BusinessRules.md](bin/Debug/net10.0/BusinessRules.md)
beside the API assembly (use `Release` instead of `Debug` for a release build).
Edit the source comments, not the generated guide.

Define each rule once in a `<businessRule>` XML comment in Core. Use that ID around
each block that implements it. For example, in `ReviewService.CreateReviewAsync`:

```csharp
// BR-003 start
// BR-003 notes: Count all reviews, not just the items on the current page.
var reviews = await unitOfWork.Reviews.GetReviewsAsync(new PagingParameters(), movieId);
if (reviews.TotalItems >= 10)
    return ServiceResult<ReviewDTO>.Failure(ServiceError.Conflict,
        ErrorMessages.MovieReviewLimitReached);
// BR-003 finish
```

Use one marker per line. Notes are optional and can repeat inside a block.
Use separate blocks for separate checks, even when they share an ID. Do not nest blocks.
For SQL files use `-- BR-003 start`, `-- BR-003 notes: ...` and `-- BR-003 finish`.
The guide reads source files, not stored procedures on a running database.
