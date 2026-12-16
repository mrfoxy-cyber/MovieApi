namespace MovieAPI.Presentation.Responses;

public sealed record MoviePatchResponse : MovieDetailDTO
{
    public string Message { get; }
    public string[] PatchedFields { get; }

    public MoviePatchResponse(string[] fields, MovieDetailDTO result) : base(result)
    {
        Message = fields.Length == 0 ? "No changes requested." : "Movie updated.";
        PatchedFields = fields;
    }
}
