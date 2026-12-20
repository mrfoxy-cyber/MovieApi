using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Models;
using MovieAPI.Data;
using MovieAPI.Data.ChangeTracking;
using Xunit;

namespace MovieAPI.Tests.MetaTests.Coverage;

/// <summary>Drive the real capture code from EF's model so a new column cannot silently skip review.</summary>
[Trait("Priority", "Critical")]
public partial class FrontierCoverageTests
{
    private const int Id = 17;
    private static readonly DateTime BirthDate = new(1985, 8, 20);
    private static MovieContext OpenContext() => new(new DbContextOptionsBuilder<MovieContext>().UseSqlServer().Options);

    private static IEnumerable<(IEntityType Entity, IProperty Field, EntityState State)> Writes()
    {
        using var db = OpenContext();
        foreach (var type in db.Model.GetEntityTypes().Where(t => t.GetTableName() != null))
        foreach (var property in type.GetProperties())
        {
            // Keys have their own tests. SQL owns creation timestamps and temporal periods.
            if (property.IsPrimaryKey()) continue;
            if (property.GetBeforeSaveBehavior() == PropertySaveBehavior.Save)
                yield return (type, property, EntityState.Added);
            if (property.GetAfterSaveBehavior() == PropertySaveBehavior.Save)
                yield return (type, property, EntityState.Modified);
        }
    }

    public static IEnumerable<object[]> WritableFields()
    {
        foreach (var (entity, field, state) in Writes())
            yield return [entity.Name, field.Name, state];
    }

    public static IEnumerable<object[]> NullableFields()
    {
        foreach (var (entity, field, state) in Writes())
            if (state == EntityState.Modified && field.IsNullable)
                yield return [entity.Name, field.Name];
    }

    // Some entities initialize properties before tracking begins. Always pick a different value.
    private static object DifferentValue(PropertyEntry field)
    {
        var property = field.Metadata;
        var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        var current = field.CurrentValue;

        if (type == typeof(string))
        {
            int length = Math.Min(3, property.GetMaxLength() ?? 3);
            return Equals(current, "SEK"[..length]) ? "USD"[..length] : "SEK"[..length];
        }
        if (type == typeof(bool)) return current is not true;
        if (type == typeof(int)) return current is 42 ? 43 : 42;
        if (type == typeof(decimal)) return current is 12.50m ? 13m : 12.50m;
        if (type == typeof(DateTime)) return Equals(current, BirthDate) ? BirthDate.AddDays(1) : BirthDate;
        if (type == typeof(DateTimeOffset))
            return Equals(current, DateTimeOffset.UnixEpoch) ? DateTimeOffset.UnixEpoch.AddDays(1) : DateTimeOffset.UnixEpoch;
        if (type.IsEnum && Enum.GetValues(type).Cast<object>().FirstOrDefault(v => !v.Equals(current)) is { } value)
            return value;

        throw new NotSupportedException(
            $"Cannot generate a different {type.Name} for {property.DeclaringType.ShortName()}.{property.Name}. Extend DifferentValue.");
    }

    private static PropertyEntry NewField(MovieContext db, string entity, string property)
    {
        var type = db.Model.FindEntityType(entity)!;
        var entry = db.Entry(Activator.CreateInstance(type.ClrType)!);
        entry.Property(Assert.Single(type.FindPrimaryKey()!.Properties).Name).CurrentValue = Id;
        return entry.Property(property);
    }

    private static PropertyEntry StageWrite(MovieContext db, string entity, string property, EntityState state)
    {
        var field = NewField(db, entity, property);
        var entry = field.EntityEntry;
        entry.State = state == EntityState.Added ? EntityState.Added : EntityState.Unchanged;
        field.CurrentValue = DifferentValue(field);
        Assert.Equal(state, entry.State);
        if (state == EntityState.Modified)
            Assert.Equal(property, Assert.Single(entry.Properties, p => p.IsModified).Metadata.Name);
        return field;
    }

    [Theory]
    [MemberData(nameof(WritableFields))]
    public void EveryWritableFieldHasFrontierCoverage(string entity, string property, EntityState state)
    {
        using var db = OpenContext();
        var field = StageWrite(db, entity, property, state);
        var frontier = db.ChangeTracker.CaptureChanges().Frontier;
        var write = new FieldWrite(field.EntityEntry.Metadata.ClrType, Id, property, IsNull: false);
        Assert.Contains(write, frontier.WrittenFields);
        if (state == EntityState.Modified)
            Assert.Equal(write, Assert.Single(frontier.WrittenFields));

        if (field.Metadata.IsForeignKey())
            Assert.Contains(new ReferenceEdit(property, Assert.IsType<int>(field.CurrentValue), false), frontier.References);
        if (field.Metadata.GetMaxLength() is int limit && field.CurrentValue is string text)
            Assert.Contains(new TextLength(property, text.Length, limit), frontier.TextLengths);
    }

    [Theory]
    [MemberData(nameof(NullableFields))]
    public void ClearingAnyNullableFieldStillProducesAWrite(string entity, string property)
    {
        using var db = OpenContext();
        var field = NewField(db, entity, property);
        field.CurrentValue = DifferentValue(field);
        field.EntityEntry.State = EntityState.Unchanged;
        field.CurrentValue = null;
        Assert.True(field.IsModified);

        var changes = db.ChangeTracker.CaptureChanges().Frontier;
        var cleared = new FieldWrite(field.EntityEntry.Metadata.ClrType, Id, property, IsNull: true);
        Assert.Equal(cleared, Assert.Single(changes.WrittenFields));
        Assert.Empty(changes.TextLengths);
    }

    [Fact]
    public void SameLengthEditsRemainDistinctAcrossRowsAndTypes()
    {
        using var db = OpenContext();
        var first = new Review { Id = Id, Comment = "Old" };
        var second = new Review { Id = Id + 1, Comment = "Old" };
        var movie = new MovieMetadata { Id = Id, Title = "Film", Country = "USA" };
        db.AttachRange(first, second, movie);
        first.Comment = second.Comment = "New";
        movie.Country = "EST";
        movie.PosterPath = "film.png";

        var changes = db.ChangeTracker.CaptureChanges().Frontier;
        db.ChangeTracker.Clear();
        Assert.Equal(4, changes.WrittenFields.Length);
        Assert.Contains(new FieldWrite(typeof(Review), Id, nameof(Review.Comment), false), changes.WrittenFields);
        Assert.Contains(new FieldWrite(typeof(Review), Id + 1, nameof(Review.Comment), false), changes.WrittenFields);
        Assert.Contains(new FieldWrite(typeof(MovieMetadata), Id, nameof(MovieMetadata.Country), false), changes.WrittenFields);
        Assert.Contains(new FieldWrite(typeof(MovieMetadata), Id, nameof(MovieMetadata.PosterPath), false), changes.WrittenFields);
        Assert.Empty(changes.Titles);
    }

    [Fact]
    public async Task PersonEditsDistinguishClearingABirthDateFromLeavingItAlone()
    {
        using var db = OpenContext();
        db.Attach(new Person { Id = Id, Name = "Ann", LastName = "Lee", BirthDate = BirthDate });
        var persons = TestPersistence.Work(db).Persons;

        await persons.StageUpdateAsync(Id, new("Anne", "Lee", BirthDate));
        var rename = db.ChangeTracker.CaptureChanges().Frontier;
        Assert.Equal(new RequiredText(TextField.Name, "Anne"), Assert.Single(rename.RequiredTexts));
        Assert.Equal(new FieldWrite(typeof(Person), Id, nameof(Person.Name), false), Assert.Single(rename.WrittenFields));

        db.ChangeTracker.AcceptAllChanges();
        await persons.StageUpdateAsync(Id, new("Anne", "Lee", null));
        var cleared = db.ChangeTracker.CaptureChanges().Frontier;
        Assert.Equal(new FieldWrite(typeof(Person), Id, nameof(Person.BirthDate), true), Assert.Single(cleared.WrittenFields));
        Assert.Empty(cleared.RequiredTexts);
    }

    [Fact]
    public void InsertsAndDeletesKeepTheirEntityKeys()
    {
        using var db = OpenContext();
        foreach (var type in db.Model.GetEntityTypes().Where(t => t.GetTableName() != null && t.Name != "MovieActor"))
        {
            var key = Assert.Single(type.FindPrimaryKey()!.Properties);
            var entry = db.Entry(Activator.CreateInstance(type.ClrType)!);
            entry.Property(key.Name).CurrentValue = Id;
            entry.State = EntityState.Added;
            var inserted = db.ChangeTracker.CaptureChanges().Frontier;
            Assert.True(inserted.Added.Contains(type.ClrType, Id), type.Name);
            var expected = entry.Properties.Where(p => !p.Metadata.IsPrimaryKey() &&
                p.Metadata.GetBeforeSaveBehavior() == PropertySaveBehavior.Save)
                .Select(p => new FieldWrite(type.ClrType, Id, p.Metadata.Name, p.CurrentValue is null));
            Assert.Equal(expected.OrderBy(w => w.Field), inserted.WrittenFields.OrderBy(w => w.Field));
            entry.State = EntityState.Unchanged;
            Assert.Empty(db.ChangeTracker.CaptureChanges().Frontier.WrittenFields);
            entry.State = EntityState.Deleted;
            var removed = db.ChangeTracker.CaptureChanges().Frontier;
            Assert.True(removed.Deleted.Contains(type.ClrType, Id), type.Name);
            Assert.Empty(removed.WrittenFields);
            db.ChangeTracker.Clear();
        }
    }

    [Fact]
    public async Task CastRepositoryPreservesBothKeysOnAssignmentAndRemoval()
    {
        using var db = OpenContext();
        await TestPersistence.Work(db).Actors.StageActorAssignmentToMovieAsync(actorId: 31, movieId: Id);
        var added = db.ChangeTracker.CaptureChanges().Frontier;
        Assert.Empty(added.WrittenFields);
        Assert.Equal(new Credit(Id, 31), Assert.Single(added.AddedCredits));
        Assert.Contains(new ReferenceEdit("MovieId", Id, false), added.References);
        Assert.Contains(new ReferenceEdit("ActorId", 31, false), added.References);

        db.ChangeTracker.AcceptAllChanges();
        Assert.Single(db.ChangeTracker.Entries()).State = EntityState.Deleted;
        Assert.Equal(new Credit(Id, 31), Assert.Single(db.ChangeTracker.CaptureChanges().Frontier.RemovedCredits));
    }
}
