namespace Shared.Blazor.Components.Paging;

public sealed record PaginationSnapshot(
    int CurrentPage, int TotalPages, bool Busy = false, int MaxSlots = int.MaxValue)
{
    public int SlotLimit => Math.Min(TotalPages, MaxSlots);
    public bool CanGoPrevious => !Busy && CurrentPage > 1;
    public bool CanGoNext => !Busy && CurrentPage < TotalPages;
    public bool CanGoTo(int page) => !Busy && page >= 1 && page <= TotalPages && page != CurrentPage;
}
