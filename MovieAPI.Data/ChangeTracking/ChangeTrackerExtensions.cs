using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace MovieAPI.Data.ChangeTracking;

internal static class ChangeTrackerExtensions
{
    /// <summary>Capture the pending edits and temporary key handles for one save attempt.</summary>
    internal static TrackedChanges CaptureChanges(this ChangeTracker tracker) => new(tracker);
}
