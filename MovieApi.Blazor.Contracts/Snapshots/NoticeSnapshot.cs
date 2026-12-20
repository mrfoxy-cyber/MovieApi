namespace MovieApi.Blazor.Contracts.Snapshots;

public sealed record NoticeSnapshot(string Message, string? ActionLabel = null)
{
    public static NoticeSnapshot GenresUnavailable { get; } = new("Genres unavailable.", "Retry genres");
    public static NoticeSnapshot AgeOptionsUnavailable { get; } = new("Age options unavailable.", "Retry age options");
    public static NoticeSnapshot Loading { get; } = new("Loading movies…");
    public static NoticeSnapshot PageFailed(int page) => new($"Couldn't load page {page}.", "Try again");
    public static NoticeSnapshot Empty(bool filtered) => new("No movies found.", filtered ? "Clear filters" : null);
}
