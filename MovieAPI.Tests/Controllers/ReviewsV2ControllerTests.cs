using Microsoft.AspNetCore.Mvc;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Presentation.Controllers;
using MovieAPI.Contracts.ServiceResults;
using Xunit;

namespace MovieAPI.Tests.Controllers;

[Trait("Priority", "Normal")]
public class ReviewsV2ControllerTests
{
    [Fact]
    public async Task GetAllReviewsReturnsRequestedPage()
    {
        var paging = new PagingParameters { Page = 2, PageSize = 3 };
        var item = new ReviewDTO { Id = 4, ReviewerName = "Alex Rivera", Rating = 5 };
        var page = new PagedResult<ReviewDTO>([item], 4, 2, 3);
        var service = ControllerTestServices.Returns<IReviewService, PagedResult<ReviewDTO>>(
            nameof(IReviewService.GetAllReviewsAsync), page, paging);
        var controller = new ReviewsV2Controller(new ControllerTestServices { Reviews = service });

        var response = await controller.GetAllReviews(paging);

        Assert.Same(page, Assert.IsType<OkObjectResult>(response.Result).Value);
    }

    [Theory]
    [InlineData(true, "REVIEW_ARCHIVED", "Review archived", "This review has been archived and is no longer active.")]
    [InlineData(false, "REVIEW_NOT_FOUND", "Resource not found", "The review does not exist.")]
    public async Task GetReviewByIdDistinguishesArchivedAndMissingReviews(
        bool archived, string code, string title, string detail)
    {
        ReviewLookupResult result = archived ? new ReviewLookupResult.Archived() : new ReviewLookupResult.NotFound();
        var service = ControllerTestServices.Returns<IReviewService, ReviewLookupResult>(
            nameof(IReviewService.GetReviewByIdAsync), result, 4);
        var controller = new ReviewsV2Controller(new ControllerTestServices { Reviews = service });

        var response = await controller.GetReviewById(4);

        var error = Assert.IsType<ObjectResult>(response.Result);
        Assert.Equal(404, error.StatusCode);
        var problem = Assert.IsType<ProblemDetails>(error.Value);
        Assert.Equal(code, problem.Extensions["code"]);
        Assert.Equal(title, problem.Title);
        Assert.Equal(detail, problem.Detail);
    }

    [Fact]
    public async Task GetReviewsReturnsPageForRequestedMovie()
    {
        var paging = new PagingParameters { Page = 2, PageSize = 3 };
        var page = new PagedResult<ReviewDTO>([], 2, 2, 3);
        var service = ControllerTestServices.Returns<IReviewService, ServiceResult<PagedResult<ReviewDTO>>>(
            nameof(IReviewService.GetReviewsByMovieIdAsync), ServiceResult<PagedResult<ReviewDTO>>.Success(page), 7, paging);
        var controller = new ReviewsV2Controller(new ControllerTestServices { Reviews = service });

        var response = await controller.GetReviews(7, paging);

        Assert.Same(page, Assert.IsType<OkObjectResult>(response.Result).Value);
    }

    [Fact]
    public async Task CreateReviewReturnsSavedReviewAndLookupRoute()
    {
        var request = new ReviewCreateDTO { ReviewerId = 3, Rating = 5 };
        var saved = new ReviewDTO { Id = 4, ReviewerName = "Alex Rivera", Rating = 5 };
        var service = ControllerTestServices.Returns<IReviewService, ServiceResult<ReviewDTO>>(
            nameof(IReviewService.CreateReviewAsync), ServiceResult<ReviewDTO>.Success(saved), 7, request);
        var controller = new ReviewsV2Controller(new ControllerTestServices { Reviews = service });

        var response = await controller.CreateReview(7, request);

        var created = Assert.IsType<CreatedAtActionResult>(response.Result);
        Assert.Equal(nameof(ReviewsV2Controller.GetReviewById), created.ActionName);
        Assert.Equal(saved.Id, created.RouteValues!["id"]);
        Assert.Same(saved, created.Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteReviewReflectsServiceOutcome(bool deleted)
    {
        var result = deleted ? ServiceResult<bool>.Success(true) : ServiceResult<bool>.NotFound("Missing");
        var service = ControllerTestServices.Returns<IReviewService, ServiceResult<bool>>(
            nameof(IReviewService.DeleteReviewAsync), result, 4);
        var controller = new ReviewsV2Controller(new ControllerTestServices { Reviews = service });

        var response = await controller.DeleteReview(4);

        if (deleted) Assert.IsType<NoContentResult>(response);
        else Assert.IsType<NotFoundResult>(response);
    }
}
