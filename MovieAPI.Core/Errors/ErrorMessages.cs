namespace MovieAPI.Core.Errors;

// Application-defined error text shared by validation, services, repositories, and controllers.
// Constants also work in validation attributes; methods supply values for contextual messages.
public static class ErrorMessages
{
    public const string MovieNotFound = "The movie does not exist.";
    public const string NoReviewedMovies = "No movies have reviews yet.";
    public const string ActorNotFound = "The actor does not exist.";
    public const string GenreNotFound = "The genre does not exist.";
    public const string ReviewerNotFound = "The reviewer does not exist.";
    public const string ReviewNotFound = "The review does not exist.";
    public const string ReviewArchivedTitle = "Review archived";
    public const string ReviewArchived = "This review has been archived and is no longer active.";
    public const string LanguageNotFound = "The language does not exist.";
    public const string CurrencyNotFound = "The currency does not exist.";
    public const string BudgetNotFound = "The budget does not exist.";
    public const string PersonNotFound = "The person does not exist.";
    public const string NameRequired = "A name is required.";
    public const string LastNameRequired = "A last name is required.";
    public const string RatingOutOfRange = "Rating must be between 1 and 5.";

    public const string MovieTitleRequired = "Please enter a movie title.";
    public const string MovieTitleNotTrimmed = "Remove leading and trailing whitespace from the movie title.";
    public const string MovieDurationOutOfRange = "Duration must be at least one second.";
    public const string MovieYearOutOfRange = "Year must be between 1 and 9999.";
    public static string TextTooLong(string field, int limit) => $"{field} cannot exceed {limit} characters.";
    public const string MovieTitleTooLong = "The movie title cannot exceed {1} characters.";
    public const string MovieTitleInUse = "Another movie already has this title.";
    public const string GenreNameRequired = "A genre name is required.";
    public const string GenreIdRequired = "Resolve the genre ID before staging a movie.";
    public const string GenreNameOrIdRequired = "Provide a genre name or a genre ID.";
    public const string MovieCreationYearOutOfRange = "Year must be between 1 and 3000.";
    public const string LanguageIdRequired = "Language ID is required.";
    public const string CurrencyIdRequired = "Currency ID is required.";
    public const string BudgetAmountRequired = "Budget amount is required.";
    public const string SynopsisRequired = "Synopsis is required.";
    public const string BudgetAmountNegative = "Budget amount cannot be negative.";
    public const string BudgetAmountTooLarge = "Budget amount cannot exceed 99,999,999,999,999.9999.";
    public const string BudgetAmountTooPrecise = "Budget amount can have at most four decimal places.";
    public const string BudgetNegative = "Budget cannot be negative.";
    public const string MovieFieldCannotBePatched = "The requested movie field cannot be patched.";
    public const string PatchMustReplaceField = "Use replace with an individual field.";
    public static string PatchRequiresMovieDetails(int movieId) =>
        $"This movie has no details yet. Create them first with PUT /api/v2/movies/{movieId}/details.";

    public const string ActorAlreadyAssigned = "The actor is already assigned to this movie.";
    public const string MovieAlreadyHasDetails = "The movie already has a details record.";
    public const string BudgetAlreadyAssigned = "The budget already belongs to another movie.";
    public const string GenreInUse = "The genre is used by one or more movies and cannot be deleted.";

    public const string ResourceNotFoundTitle = "Resource not found";
    public const string ConflictTitle = "Request conflicts with existing data";
    public const string ActorCannotBeDeletedTitle = "Actor cannot be deleted";
    public const string NotAcceptableTitle = "Not Acceptable";
    public const string ResponseFormatNotSupported = "The requested response format is unavailable. Use Accept: application/json.";

    public const string UnknownActorDeletionResult = "Unknown actor deletion result.";
    public const string ExpectedServiceErrorResult = "Expected a service error result.";
    public const string CreatedActorVerificationFailed = "The created actor could not be found in the database or database actor does not match up.";
    public const string MovieDisappearedDuringTransaction = "The movie disappeared during the transaction.";
    public const string MovieConnectionStringMissing = "Connection string 'MovieContext' not found.";

    public static string GenreIdNotFound(int id) =>
        $"No genre exists with ID {id}.";

    public static string GenreNameNotFound(string? name) =>
        $"The genre '{name}' does not exist.";

    public static string GenreIdentityMismatch(int id, string actualName, string? requestedName) =>
        $"Genre ID {id} belongs to '{actualName}', but you sent '{requestedName}'.";

    public static string ReviewLimitExceeded(long count, int limit) =>
        $"This movie has {count} active reviews, exceeding the limit of {limit}. The next refresh will archive the oldest reviews.";

    public static string ReviewsArchived(int count, int active) =>
        $"Archived {count} of the oldest reviews. {active} remain active. All ratings still count.";

    public static string ReviewsRestored(int count, int active) =>
        $"Restored {count} archived {(count == 1 ? "review" : "reviews")}. Active reviews now total {active}. All ratings still count.";

    public static string GenreActorLimitReached(string? genre, int limit) =>
        $"A movie in the '{genre}' genre can have at most {limit} actors.";

    public static string DocumentaryActorLimitReached(int limit) =>
        $"A Documentary movie can have at most {limit} actors.";

    public static string DocumentaryBudgetLimitExceeded(string currency, decimal limit) =>
        FormattableString.Invariant($"A Documentary budget cannot exceed {limit:0.####} {currency}.");

    public static string BudgetBelowMinimum(decimal minimum) =>
        FormattableString.Invariant($"Budget amount must be at least {minimum:0.####}.");

    public static string ActorHasMovies(int id) =>
        $"Actor {id} is assigned to one or more movies. Remove its movie associations before deleting it.";

    public static string UnexpectedActorSaveCount(int savedEntries) =>
        $"Expected 2 saved entries, but EF reported {savedEntries}.";

    public static string UnitOfWorkRequiresTask(string methodName) =>
        $"[UnitOfWork] requires {methodName} to return Task<T>.";
}
