namespace MovieAPI.Presentation.Responses;

/// <summary>The updated movie with a message and the paths supplied by the client.</summary>
public sealed record MoviePatchResponse : MovieDetailResponse
{
    public string Message { get; }
    public string[] PatchedFields { get; }

    public MoviePatchResponse(string[] fields, MovieDetailResponse result) : base(result)
    {
        Message = fields.Length == 0 ? "No changes requested." : "Movie updated.";
        PatchedFields = fields;
    }
}
