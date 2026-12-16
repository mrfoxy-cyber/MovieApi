using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Core.Models;
using MovieAPI.Data.Repositories;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.Repositories;

[CriticalAsserts]
[Trait("Priority", "Normal")]
[Trait("Category", "Integration")]
public class BirthDateTests : DatabaseFixture
{
    [Fact]
    public async Task ActorAndPersonDistinguishUnknownDatesFromAnExplicitMinimumDate()
    {
        var actors = new ActorRepository(Db);
        var persons = new PersonRepository(Db);
        var created = actors.StageInsert(new ActorWrite("Alex", "Rivera"));
        var actor = await created(await Db.SaveChangesAsync());
        var person = await Db.Set<Person>().AsNoTracking().SingleAsync();
        Assert.Null(actor.BirthDate);
        Assert.Null(person.BirthDate);

        var updated = await actors.StageUpdateAsync(actor.Id, new ActorWrite("Alex", "Rivera", DateTime.MinValue));
        await Db.SaveChangesAsync();
        Assert.Equal(DateTime.MinValue, updated!.BirthDate);
        Assert.Equal(DateTime.MinValue, (await persons.GetPersonAsync(person.Id))!.BirthDate);
        Assert.Equal(DateTime.MinValue, (await actors.GetActorAsync(actor.Id))!.BirthDate);
        Assert.Single((await actors.GetActorsByBirthYearAsync(1, new PagingParameters())).Items);

        var cleared = await persons.StageUpdateAsync(person.Id, new PersonWrite("Alex", "Rivera", null));
        await Db.SaveChangesAsync();
        Assert.Null(cleared!.BirthDate);
        Assert.Null((await persons.GetPersonAsync(person.Id))!.BirthDate);
        Assert.Null((await actors.GetActorAsync(actor.Id))!.BirthDate);
        Assert.Empty((await actors.GetActorsByBirthYearAsync(1, new PagingParameters())).Items);
    }

    [Fact]
    public async Task MigrationConvertsOnlyTheLegacyPlaceholderAndRestoresItOnRollback()
    {
        var unknown = new Actor { Person = new Person { Name = "Alex", LastName = "Rivera" } };
        var known = new Person { Name = "Bella", LastName = "Chen", BirthDate = new DateTime(1985, 8, 20) };
        Db.AddRange(unknown, known);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        var persons = new PersonRepository(Db);
        var actors = new ActorRepository(Db);
        await Db.Database.MigrateAsync("20261216131431_MoveReviewPolicyToUnitOfWork");
        Assert.Equal(DateTime.MinValue, (await persons.GetPersonAsync(unknown.Person.Id))!.BirthDate);
        Assert.Null((await actors.GetActorAsync(unknown.Id))!.BirthDate);

        await Db.Database.MigrateAsync();
        Assert.Null((await persons.GetPersonAsync(unknown.Person.Id))!.BirthDate);
        Assert.Null((await actors.GetActorAsync(unknown.Id))!.BirthDate);
        Assert.Equal(known.BirthDate, (await persons.GetPersonAsync(known.Id))!.BirthDate);
    }
}
