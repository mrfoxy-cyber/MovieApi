using MovieAPI.Contracts.Validation;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Core.Changes;
using MovieAPI.Services.BusinessRules;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[Trait("Priority", "Critical")]
public class BusinessRuleValidatorTests
{
    private readonly IBusinessRuleValidator rules = new BusinessRuleValidator();

    private IEnumerable<ValidationError> ValidateRelationships(ChangeFrontier changes, RelationshipFacts stored) =>
        rules.ValidateRelationships(rules.PlanValidation(changes).Relationships, stored);

    [Fact]
    public void AValidAmountMustAlsoMeetTheConfiguredMinimum()
    {
        var settings = new BusinessRuleSettings { MinMovieBudget = 10m };
        var error = Assert.IsType<ValidationError>(rules.ValidateMinimumBudget(settings.MinMovieBudget, 9.99m));
        Assert.Equal("BudgetAmount", error.Field);
        Assert.Equal(ErrorMessages.BudgetBelowMinimum(10m), error.Message);
        Assert.Null(rules.ValidateMinimumBudget(settings.MinMovieBudget, 10m));
    }

    [Fact]
    public void PendingAndStoredTitlesProduceTheSameConflict()
    {
        var pending = new ChangeFrontier { Titles = [new(1, "Lights"), new(2, "LIGHTS")] };
        var single = new ChangeFrontier { Titles = [new(1, "Lights")] };
        Assert.Empty(ValidateRelationships(single, new()));
        foreach (var errors in new[] { ValidateRelationships(pending, new()),
                     ValidateRelationships(single, new() { TitleExists = true }) })
        {
            var error = Assert.IsType<ConflictError>(Assert.Single(errors));
            Assert.Equal(nameof(MovieMetadata.Title), error.Field);
            Assert.Equal(ErrorMessages.MovieTitleInUse, error.Message);
        }
    }

    [Fact]
    public void BothEndsOfADetailLinkMustBeUnique()
    {
        var changes = new ChangeFrontier { Details = [new(1, 1, 2), new(2, 1, 2)] };
        var errors = ValidateRelationships(changes, new()).ToArray();
        Assert.All(errors, error => Assert.IsType<ConflictError>(error));
        Assert.Contains(errors, error => error.Message == ErrorMessages.MovieAlreadyHasDetails);
        Assert.Contains(errors, error => error.Message == ErrorMessages.BudgetAlreadyAssigned);
        var valid = changes with { Details = [new(1, 1, 2), new(2, 3, 4)] };
        Assert.Empty(ValidateRelationships(valid, new()));
    }

    [Fact]
    public void MembershipChecksOnlyRequestedPairs()
    {
        var changes = new ChangeFrontier { AddedCredits = [new(1, 2), new(3, 4)] };
        Assert.Empty(ValidateRelationships(changes, new()));
        var duplicate = new RelationshipFacts { CreditExists = true };
        var error = Assert.IsType<ConflictError>(Assert.Single(ValidateRelationships(changes, duplicate)));
        Assert.Equal(ErrorMessages.ActorAlreadyAssigned, error.Message);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void BothNewAndRemainingLinksBlockDeletion(bool added, bool remaining)
    {
        var changes = new ChangeFrontier
        {
            Deleted = new([(typeof(Actor), 7), (typeof(Genre), 9)]),
            AddedCredits = added ? [new(1, 7)] : [],
            Genres = added ? [new(1, 9)] : []
        };
        var stored = remaining ? new RelationshipFacts { ActorsWithMovies = [7], GenresWithMovies = [9] } : new();
        var errors = ValidateRelationships(changes, stored).ToArray();
        var blocked = Assert.Single(errors.OfType<ActorInUseError>());
        Assert.Equal(7, blocked.ActorId);
        Assert.Equal(ErrorMessages.ActorHasMovies(7), blocked.Message);
        Assert.Contains(errors, error => error is ConflictError && error.Message == ErrorMessages.GenreInUse);
    }

    [Fact]
    public void MissingGenreIdentifiesTheReference()
    {
        var reference = new ReferenceEdit(nameof(MovieMetadata.GenreId), 2, false);
        var error = Assert.IsType<ValidationError>(rules.MissingReference(reference));
        Assert.Equal(nameof(MovieMetadata.GenreId), error.Field);
        Assert.Equal(ErrorMessages.GenreNotFound, error.Message);
    }

    [Fact]
    public void TransferAndReactivationProtectOnlyTheDestination()
    {
        var changes = rules.PlanValidation(new() { ReleaseYears = [new(6, 1990)] });
        var plan = rules.PlanReviewRefresh(changes,
            [new(1, 2, false, false), new(3, 3, true, false), new(null, 4, false, false), new(5, null, false, false)]);

        Assert.Equal([1, 2, 3, 4, 5, 6], plan.MovieIds.Order());
        Assert.Equal([2, 3], plan.ProtectedMovies.Order());
        Assert.Null(rules.ValidateRefresh(plan, [1, 4, 5, 6]));
        foreach (var destination in new[] { 2, 3 })
        {
            var error = Assert.IsType<ConflictError>(rules.ValidateRefresh(plan, [destination]));
            Assert.Equal("The movie has reached its review limit.", error.Message);
            Assert.Null(error.Field);
        }
    }

    [Fact]
    public void PausedWorkerDoesNotDisableManualOrWriteRefresh()
    {
        var settings = new BusinessRuleSettings { AutomaticReviewRefreshEnabled = false, ReviewRefreshIntervalMinutes = 45 };
        var schedule = rules.GetReviewSchedule(settings, scheduled: true);
        Assert.False(schedule.RunNow);
        Assert.Equal(TimeSpan.FromMinutes(45), schedule.Interval);
        Assert.True(rules.GetReviewSchedule(settings, scheduled: false).RunNow);
        var changed = rules.PlanValidation(new() { Settings = new(MaxReviewsPerMovie: 5) });
        Assert.True(rules.PlanReviewRefresh(changed, []).AllMovies);
    }
}
