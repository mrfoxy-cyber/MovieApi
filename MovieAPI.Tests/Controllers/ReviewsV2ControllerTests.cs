using Microsoft.AspNetCore.Mvc;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;
using MovieAPI.Presentation.Controllers;
using MovieAPI.Core.ServiceResults;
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

    [Fact]
    public async Task GetReviewByIdReturnsNotFoundForMissingReview()
    {
        var service = ControllerTestServices.Returns<IReviewService, ReviewDTO?>(
            nameof(IReviewService.GetReviewByIdAsync), null, 4);
        var controller = new ReviewsV2Controller(new ControllerTestServices { Reviews = service });

        var response = await controller.GetReviewById(4);

        Assert.IsType<NotFoundResult>(response.Result);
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
        var service = ControllerTestServices.Returns<IReviewService, bool>(
            nameof(IReviewService.DeleteReviewAsync), deleted, 4);
        var controller = new ReviewsV2Controller(new ControllerTestServices { Reviews = service });

        var response = await controller.DeleteReview(4);

        if (deleted) Assert.IsType<NoContentResult>(response);
        else Assert.IsType<NotFoundResult>(response);
    }
}
