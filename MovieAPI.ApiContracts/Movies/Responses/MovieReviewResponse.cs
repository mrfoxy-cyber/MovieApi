namespace MovieAPI.ApiContracts.Movies.Responses;

public sealed record MovieReviewResponse(
    int Id, string ReviewerName, string? Comment, int Rating);
