namespace MovieAPI.Core.DTOs;

public sealed record MoviePatchResponse(string Message, string[] PatchedFields, MovieDTO Movie);
