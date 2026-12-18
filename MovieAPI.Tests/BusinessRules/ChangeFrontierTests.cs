using System.Runtime.CompilerServices;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Models;
using MovieAPI.Core.Rules;
using MovieAPI.Services.BusinessRules;
using MovieAPI.Services.Validation;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[Trait("Priority", "Critical")]
public class ChangeFrontierTests
{
    private readonly BusinessRuleValidator rules = new();

    [Fact]
    public void LimitExpressionsAreSharedAcrossSavesAndUseOnlyTheSuppliedValues()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<MovieLimitFacts>());
        var first = rules.PlanValidation(new() { Settings = new(MaxActorsPerDocumentary: 3) }).Limits;
        var second = rules.PlanValidation(new() { Settings = new(MaxDocumentaryBudget: 10m) }).Limits;
        Assert.Same(first.ExceedsCastLimit, second.ExceedsCastLimit);
        Assert.Same(first.ExceedsBudgetLimit, second.ExceedsBudgetLimit);

        var cast = first.ExceedsCastLimit.Compile();
        var budget = first.ExceedsBudgetLimit.Compile();
        var facts = new MovieLimitFacts { IsDocumentary = true, MaxActors = 2, MaxBudget = 10m };
        Assert.False(cast(facts));
        Assert.False(budget(facts));
        var over = facts with { CastSize = 3, Budget = 10.0001m };
        Assert.True(cast(over));
        Assert.True(budget(over));
        Assert.False(cast(over with { MaxActors = 3 }));
        Assert.False(budget(over with { MaxBudget = 10.0001m }));
        Assert.False(cast(over with { IsDocumentary = false }));
        Assert.False(budget(over with { IsDocumentary = false }));
    }

    [Fact]
    public void SharedValidatorsKeepConcurrentFrontiersAndResultsSeparate()
    {
        var validation = new ValidationService();
        Parallel.For(1, 101, movieId =>
        {
            var invalidTitle = movieId % 2 == 0;
            var changes = new ChangeFrontier
            {
                Titles = [new(movieId, invalidTitle ? " " : "Lights")],
                ReleaseYears = [new(movieId, 2001)]
            };

            var errors = validation.ValidateFields(changes);
            var plan = rules.PlanValidation(changes);
            var refresh = rules.PlanReviewRefresh(plan, []);

            Assert.Equal(invalidTitle, errors.Any());
            Assert.Same(changes, plan.Changes);
            Assert.Equal(movieId, Assert.Single(refresh.MovieIds));
        });
    }

    [Fact]
    public void FieldAndBusinessChecksShareTheSameEditsAcrossNewAndExistingMovies()
    {
        var changes = new ChangeFrontier
        {
            Added = new([(typeof(MovieMetadata), -1)]),
            ReleaseYears = [new(-1, 2025), new(7, 3001)],
            Titles = [new(-1, "Lights"), new(7, "LIGHTS")]
        };
        Assert.Empty(new ValidationService().ValidateFields(changes));

        var plan = rules.PlanValidation(changes);
        Assert.Same(changes, plan.Changes);
        Assert.Equal(7, Assert.Single(plan.MoviesWithChangedYear));
        Assert.Equal("Title", Assert.Single(rules.ValidateRelationships(plan.Relationships, new())).Field);
    }

    [Fact]
    public void TitleAndYearEditsHaveIndependentRequirements()
    {
        var title = new ChangeFrontier { Titles = [new(7, "Lights")] };
        var original = rules.PlanValidation(title);
        var revised = rules.PlanValidation(title with { ReleaseYears = [new(7, 1990)] });

        Assert.True(original.CheckRelationships);
        Assert.False(original.CheckReviews);
        Assert.Equal("Lights", Assert.Single(original.Changes.Titles).Title);
        Assert.Empty(original.MoviesWithChangedYear);
        Assert.Empty(title.ReleaseYears);
        Assert.Equal(7, Assert.Single(revised.MoviesWithChangedYear));
        Assert.False(revised.Limits.CheckCast);
        Assert.False(revised.Limits.CheckBudget);
        Assert.Empty(revised.Amounts);
        Assert.Empty(revised.Reviews);
        Assert.False(revised.RefreshAllReviews);
    }

    [Fact]
    public void RelationshipChecksCoverOwnershipMembershipAndRestrictedDeletesOnly()
    {
        Assert.True(rules.PlanValidation(new() { Details = [new(1, null, 2)] }).CheckRelationships);
        Assert.True(rules.PlanValidation(new() { AddedCredits = [new(1, 2)] }).CheckRelationships);
        Assert.True(rules.PlanValidation(new() { Deleted = new([(typeof(Actor), 2)]) }).CheckRelationships);
        Assert.True(rules.PlanValidation(new() { Deleted = new([(typeof(Genre), 2)]) }).CheckRelationships);
        var plan = rules.PlanValidation(new()
        {
            RemovedCredits = [new(1, 2)],
            Budgets = [new(3, 10m, null)],
            Deleted = new([(typeof(Review), 4)]),
            Reviews = [new(4, null, null, false), new(5, null, null, false)]
        });
        Assert.False(plan.CheckRelationships);
        Assert.Equal(4, Assert.Single(plan.Reviews).ReviewId);
    }

    [Fact]
    public void RelationshipLookupsShareTheEditsAndKeepDeletedKeysSeparate()
    {
        var changes = new ChangeFrontier
        {
            Deleted = new([(typeof(MovieMetadata), 1), (typeof(MovieDetails), 2), (typeof(Actor), 3), (typeof(Genre), 4)]),
            Titles = [new(5, "Lights")],
            Details = [new(6, 5, null)],
            AddedCredits = [new(5, -1), new(5, 7)],
            RemovedCredits = [new(1, 3)],
            Genres = [new(5, 8)]
        };
        var edits = rules.PlanValidation(changes).Relationships;
        Assert.Equal(1, Assert.Single(edits.DeletedMovies));
        Assert.Equal(2, Assert.Single(edits.DeletedDetails));
        Assert.Equal(3, Assert.Single(edits.DeletedActors));
        Assert.Equal(4, Assert.Single(edits.DeletedGenres));
        Assert.Equal(changes.Titles, edits.Titles);
        Assert.Equal(changes.Details, edits.Details);
        Assert.Equal(changes.Genres, edits.Genres);
        Assert.Equal(changes.AddedCredits, edits.AddedCredits);
        Assert.Equal(changes.RemovedCredits, edits.RemovedCredits);
        Assert.Equal(new Credit(5, 7), Assert.Single(edits.Membership));
    }

    [Fact]
    public void ReferencesAndProposedMinimumDoNotStartUnrelatedChecks()
    {
        var changes = new ChangeFrontier
        {
            References = [new("GenreId", 12, true)],
            Settings = new(MinMovieBudget: 25m),
            Added = new([(typeof(Genre), -1), (typeof(Currencies), -2)])
        };
        var plan = rules.PlanValidation(changes);
        Assert.Equal(changes.References, plan.References);
        Assert.Equal(25m, plan.MinimumBudget);
        Assert.Empty(plan.Amounts);
        Assert.False(plan.CheckRelationships);
        Assert.False(plan.CheckReviews);
        Assert.Equal(-1, Assert.Single(plan.Limits.AddedGenres));
        Assert.Equal(-2, Assert.Single(plan.Limits.AddedCurrencies));
        Assert.False(plan.Limits.CheckCast);
        Assert.False(plan.Limits.CheckBudget);
        var next = rules.PlanValidation(new() { Budgets = [new(3, 0m, null), new(4, null, 2)] });
        Assert.Null(next.MinimumBudget);
        Assert.Equal(0m, Assert.Single(next.Amounts));
    }

    [Fact]
    public void ReviewPlanningKeepsDeletesAndNewReviewsButSkipsEditsThatCannotChangeVisibility()
    {
        var plan = rules.PlanValidation(new()
        {
            Added = new([(typeof(Review), -1)]),
            Deleted = new([(typeof(Review), 2)]),
            Reviews = [new(-1, 5, false, true), new(2, null, null, false), new(3, null, null, false),
                new(4, null, false, false), new(5, null, null, true), new(6, 7, null, false)]
        });
        Assert.Equal(-1, Assert.Single(plan.AddedReviews));
        Assert.Equal(2, Assert.Single(plan.DeletedReviews));
        Assert.Equal([-1, 2, 4, 5, 6], plan.Reviews.Select(r => r.ReviewId));
        Assert.True(plan.CheckReviews);
        Assert.False(plan.RefreshAllReviews);
        Assert.True(rules.PlanValidation(new() { Settings = new(MaxReviewsPerMovie: 5) }).RefreshAllReviews);
        Assert.True(rules.PlanValidation(new() { Settings = new(MaxReviewsPerOlderMovie: 3) }).RefreshAllReviews);
        Assert.True(rules.PlanValidation(new() { Settings = new(OlderMovieAgeThreshold: 10) }).RefreshAllReviews);
    }

    [Fact]
    public void ChangesToGenreAndRenamesToDocumentaryRequestBothLimits()
    {
        var changes = new ChangeFrontier
        {
            Added = new([(typeof(MovieMetadata), -4)]),
            Genres = [new(7, 2), new(-4, 1)],
            RenamedGenres = [new(8, "DOCUMENTARY"), new(9, "Drama")]
        };
        var limits = rules.PlanValidation(changes).Limits;
        Assert.Equal(7, Assert.Single(limits.MovieIds));
        Assert.Equal(8, Assert.Single(limits.GenreIds));
        Assert.True(limits.CheckCast);
        Assert.True(limits.CheckBudget);
    }

    [Fact]
    public void AReplacementNeedsMembershipChecksButOnlyNetAdditionsCanExceedTheCastLimit()
    {
        var plan = rules.PlanValidation(new ChangeFrontier
        {
            AddedCredits = [new(7, 5), new(8, -1), new(-2, 4)],
            RemovedCredits = [new(7, 4)]
        });
        Assert.Equal(new Credit(7, 5), Assert.Single(plan.Relationships.Membership));
        Assert.Equal([-2, 8], plan.Limits.IncreasedCasts.Order());
        Assert.False(plan.Limits.CheckBudget);
    }

    [Fact]
    public void CastInputsDistinguishGrowthFromReplacementsAndUnrelatedRenames()
    {
        var changes = new ChangeFrontier
        {
            AddedCredits = [new(7, 5)],
            RemovedCredits = [new(7, 4)],
            RenamedGenres = [new(3, "Drama")]
        };
        var replacement = rules.PlanValidation(changes).Limits;
        Assert.False(replacement.CheckCast);
        Assert.False(replacement.CheckBudget);

        var growth = rules.PlanValidation(changes with { RemovedCredits = [] }).Limits;
        Assert.Equal(7, Assert.Single(growth.IncreasedCasts));
        Assert.True(growth.CheckCast);
        Assert.False(growth.CheckBudget);
    }

    [Fact]
    public void BudgetInputsKeepDetailsBudgetsCurrenciesAndGlobalChangesSeparate()
    {
        var edits = rules.PlanValidation(new()
        {
            Details = [new(12, null, 40)],
            Budgets = [new(40, null, 6)],
            RenamedCurrencies = [7]
        }).Limits;
        Assert.Equal(12, Assert.Single(edits.DetailsIds));
        Assert.Equal(40, Assert.Single(edits.BudgetIds));
        Assert.Equal(7, Assert.Single(edits.CurrencyIds));
        Assert.True(edits.CheckBudget);
        Assert.False(edits.AllBudgets);
        Assert.False(edits.CheckCast);

        var global = rules.PlanValidation(new() { Settings = new(MaxDocumentaryBudget: 500m) }).Limits;
        Assert.True(global.AllBudgets);
        Assert.True(global.CheckBudget);
        Assert.False(global.CheckCast);
        Assert.Empty(global.BudgetIds);
    }

    [Fact]
    public void OnlyWrittenAmountsNeedAMinimumAndOnlyChangedSettingsExpandTheScope()
    {
        var plan = rules.PlanValidation(new ChangeFrontier
        {
            Budgets = [new(17, 0m, null), new(18, null, 2)],
            Settings = new(MaxActorsPerDocumentary: 10, OlderMovieAgeThreshold: 21)
        });
        Assert.Equal(0m, Assert.Single(plan.Amounts));
        Assert.Equal([17, 18], plan.Limits.BudgetIds.Order());
        Assert.True(plan.Limits.AllCasts);
        Assert.False(plan.Limits.AllBudgets);
        Assert.True(plan.RefreshAllReviews);
    }

    [Fact]
    public void APartialDetailEditDoesNotClaimTheUnwrittenKey()
    {
        var changes = new ChangeFrontier
        {
            Details = [new(1, null, 2), new(2, null, 3), new(3, 5, null), new(4, 6, null)]
        };
        Assert.Empty(rules.ValidateRelationships(rules.PlanValidation(changes).Relationships, new()));
    }

    [Fact]
    public void IdentitySetsSeparateTypesAndDoNotRetainMutableInputs()
    {
        var keys = new List<(Type, int)> { (typeof(MovieMetadata), 7), (typeof(MovieMetadata), 7), (typeof(Budget), 7) };
        var changes = new ChangeFrontier { Added = new(keys), Deleted = new([(typeof(Review), 7)]) };
        keys.Clear();

        Assert.Equal(7, Assert.Single(changes.Added.For<MovieMetadata>()));
        Assert.Equal(7, Assert.Single(changes.Added.For<Budget>()));
        Assert.Empty(changes.Added.For<Review>());
        Assert.True(changes.Deleted.Contains(typeof(Review), 7));
        Assert.Empty(changes.Deleted.For<MovieMetadata>());
    }
}
