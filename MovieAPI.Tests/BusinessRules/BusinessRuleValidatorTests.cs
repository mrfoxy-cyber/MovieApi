using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Services.BusinessRules;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[Trait("Priority", "Critical")]
public class BusinessRuleValidatorTests
{
    private readonly IBusinessRuleValidator rules = new BusinessRuleValidator();

    [Fact]
    public void PendingAndStoredTitlesProduceTheSameConflict()
    {
        var pending = new PendingChanges { Titles = ["Lights", "LIGHTS"] };
        var stored = new PendingChanges { Titles = ["Lights"], StoredTitleMatch = true };
        foreach (var changes in new[] { pending, stored })
        {
            var error = Assert.Throws<BusinessRuleConflictException>(() => rules.Validate(changes));
            Assert.Equal(nameof(MovieMetadata.Title), error.Field);
            Assert.Equal(ErrorMessages.MovieTitleInUse, error.Message);
        }
    }

    [Fact]
    public void BothEndsOfADetailLinkMustBeUnique()
    {
        var changes = new PendingChanges { DetailMovieIds = [1, 1], DetailBudgetIds = [2, 2] };
        var movie = Assert.Throws<BusinessRuleConflictException>(() => rules.Validate(changes));
        Assert.Equal(ErrorMessages.MovieAlreadyHasDetails, movie.Message);
        changes.DetailMovieIds = [1, 3];
        var budget = Assert.Throws<BusinessRuleConflictException>(() => rules.Validate(changes));
        Assert.Equal(ErrorMessages.BudgetAlreadyAssigned, budget.Message);
        changes.DetailBudgetIds = [2, 4];
        Assert.False(rules.Validate(changes).RequiresRefresh);
    }

    [Fact]
    public void MembershipComparesPairsAcrossMovies()
    {
        var changes = new PendingChanges();
        changes.AddedCredits.Add((1, 2));
        changes.AddedCredits.Add((3, 4));
        changes.StoredCredits.Add((1, 4));
        rules.Validate(changes);
        changes.StoredCredits.Add((3, 4));
        var error = Assert.Throws<BusinessRuleConflictException>(() => rules.Validate(changes));
        Assert.Equal(ErrorMessages.ActorAlreadyAssigned, error.Message);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void BothNewAndRemainingLinksBlockDeletion(bool added, bool remaining)
    {
        var changes = new PendingChanges();
        changes.DeletedActors.Add(new(7, added, remaining));
        changes.DeletedGenres.Add(new(9, added, remaining));
        Assert.Throws<ActorHasMoviesException>(() => rules.Validate(changes));
        changes.DeletedActors.Clear();
        var error = Assert.Throws<BusinessRuleConflictException>(() => rules.Validate(changes));
        Assert.Equal(ErrorMessages.GenreInUse, error.Message);
    }

    [Fact]
    public void MissingGenreIsReportedBeforeOtherConflicts()
    {
        var changes = new PendingChanges { StoredTitleMatch = true };
        changes.References.Add(new(nameof(MovieMetadata.GenreId), 2, 1));
        var error = Assert.Throws<BusinessRuleValidationException>(() => rules.Validate(changes));
        Assert.Equal(nameof(MovieMetadata.GenreId), error.Field);
        Assert.Equal(ErrorMessages.GenreNotFound, error.Message);
    }

    [Fact]
    public void TransferAndReactivationProtectOnlyTheDestination()
    {
        var changes = new PendingChanges();
        changes.Reviews.Add(new(1, 2, false, false));
        changes.Reviews.Add(new(3, 3, true, false));
        changes.Reviews.Add(new(null, 4, false, false));
        changes.Reviews.Add(new(5, null, false, false));
        changes.MoviesWithChangedYear.Add(6);

        var plan = rules.Validate(changes);

        Assert.Equal([1, 2, 3, 4, 5, 6], plan.MovieIds.Order());
        Assert.Equal([2, 3], plan.ProtectedMovies.Order());
        rules.ValidateRefresh(plan, [1, 4, 5, 6]);
        Assert.Throws<BusinessRuleConflictException>(() => rules.ValidateRefresh(plan, [2]));
        Assert.Throws<BusinessRuleConflictException>(() => rules.ValidateRefresh(plan, [3]));
    }

    [Fact]
    public void PausedWorkerDoesNotDisableManualOrWriteRefresh()
    {
        var settings = new BusinessRuleSettings { AutomaticReviewRefreshEnabled = false, ReviewRefreshIntervalMinutes = 45 };
        var schedule = rules.GetReviewSchedule(settings, scheduled: true);
        Assert.False(schedule.RunNow);
        Assert.Equal(TimeSpan.FromMinutes(45), schedule.Interval);
        Assert.True(rules.GetReviewSchedule(settings, scheduled: false).RunNow);
        Assert.True(rules.Validate(new PendingChanges { ReviewLimitsChanged = true }).AllMovies);
    }

    [Fact]
    public void CreationAndUpdateUseDistinctYearLimits()
    {
        rules.ValidateField(new ReleaseYear(3001, Creating: false));
        var error = Assert.Throws<BusinessRuleValidationException>(() =>
            rules.ValidateField(new ReleaseYear(3001, Creating: true)));
        Assert.Equal(ErrorMessages.MovieCreationYearOutOfRange, error.Message);
    }
}
