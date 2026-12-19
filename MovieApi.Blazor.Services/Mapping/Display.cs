namespace MovieApi.Blazor.Services.Mapping;

// Display rules only change what the reader sees. The original data stays untouched.
public static class Display
{
    public const string Missing = "Missing";

    public static string Text(string? value, string fallback = Missing)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        return value;
    }

    // Show seconds for short clips and whole minutes for longer runtimes.
    public static string Duration(int seconds)
    {
        if (seconds <= 0) return Missing;
        if (seconds < 60) return $"{seconds}s";

        var hours = seconds / 3600;
        var minutes = seconds / 60 % 60;

        if (hours == 0) return $"{minutes}m";
        if (minutes == 0) return $"{hours}h";
        return $"{hours}h {minutes}m";
    }
}
