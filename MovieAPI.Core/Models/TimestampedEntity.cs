namespace MovieAPI.Core.Models;

public abstract class TimestampedEntity
{
    // SQL Server supplies this on insert. Older rows have no recorded creation time.
    public DateTimeOffset? CreatedAtUtc { get; private set; }
}
