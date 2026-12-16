using System.Diagnostics.CodeAnalysis;

namespace MovieAPI.Contracts.DTOs;

internal static class TextCleanup
{
    [return: NotNullIfNotNull(nameof(value))]
    public static string? Trim(string? value) => value?.Trim();
}
