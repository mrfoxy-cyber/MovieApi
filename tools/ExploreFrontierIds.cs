#:project ../MovieAPI.Core/MovieAPI.Core.csproj

// From the repository root, run: dotnet run --file tools/ExploreFrontierIds.cs
using MovieAPI.Core.Changes;

// We intend to move review 42 to movie 17.
int reviewNumber = 42;
int movieNumber = 17;

// 1. Both numbers fit the existing constructor, even in the wrong order.
var swapped = new ReviewEdit(movieNumber, reviewNumber, null, false);
Console.WriteLine($"Swapped integers compiled: review {swapped.ReviewId}, movie {swapped.MovieId}");

// 2. Assign meaning once, where the builder reads the tracked values.
var review = new ReviewId(reviewNumber);
var movie = new MovieId(movieNumber);
var edit = new TypedReviewEdit(review, movie, null, false);
Console.WriteLine($"Typed edit: review {edit.ReviewId.Value}, movie {edit.MovieId?.Value}");

// Uncomment this line to see the compiler reject both arguments with CS1503.
// var mistake = new TypedReviewEdit(movie, review, null, false);

// 3. Preserve the frontier's partial writes and temporary keys.
var archiveOnly = new TypedReviewEdit(review, null, true, false);
var newGraph = new TypedReviewEdit(new ReviewId(-1), new MovieId(-2), false, true);
if (archiveOnly.MovieId is not null || newGraph.MovieId?.Value != -2 || newGraph.ReviewId.Value != -1)
    throw new InvalidOperationException("The frontier lost an omitted field or temporary key.");
Console.WriteLine("Omitted fields and temporary keys preserved.");

public readonly record struct ReviewId(int Value);
public readonly record struct MovieId(int Value);
public readonly record struct TypedReviewEdit(
    ReviewId ReviewId, MovieId? MovieId, bool? Archived, bool CreationTimeChanged);
