using System.Text.Json.Serialization;
using MovieAPI.Contracts.DTOs;

namespace MovieAPI.Presentation.Responses;

/// <summary>The updated movie with a message and the paths supplied by the client.</summary>
public sealed record MoviePatchResponse : MovieDetailResponse
{
    public string Message { get; }
    public string[] PatchedFields { get; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReviewLimitNotice { get; }

    public MoviePatchResponse(string[] fields, MovieDTO movie) : base(MovieDetailResponse.From(movie))
    {
        ReviewLimitNotice = movie.ReviewLimitNotice;
        Message = fields.Length == 0 ? "No changes requested." : "Movie updated.";
        PatchedFields = fields;
    }
}
