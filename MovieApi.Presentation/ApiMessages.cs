namespace MovieAPI.Presentation;

public static class ApiMessages
{
    public const string ReviewArchivedTitle = "Review archived";
    public const string ReviewArchived = "This review has been archived and is no longer active.";
    public const string ResourceNotFoundTitle = "Resource not found";
    public const string ConflictTitle = "Request conflicts with existing data";
    public const string ActorCannotBeDeletedTitle = "Actor cannot be deleted";
    public const string NotAcceptableTitle = "Not Acceptable";
    public const string ResponseFormatNotSupported = "The requested response format is unavailable. Use Accept: application/json.";
    public const string UnknownActorDeletionResult = "Unknown actor deletion result.";
    public const string ExpectedServiceErrorResult = "Expected a service error result.";
}
