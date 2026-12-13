namespace MovieAPI.Core.DTOs;

internal static class TextCleanup
{
    public static string Trim(string? value) => value?.Trim() ?? string.Empty;
}
