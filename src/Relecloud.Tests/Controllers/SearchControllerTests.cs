using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Relecloud.Web.Api.Controllers;
using Relecloud.Web.Models.Search;
using Relecloud.Web.Models.Services;

namespace Relecloud.Tests.Controllers;

public class SearchControllerTests
{
    [Fact]
    public async Task SearchConcertsAsync_ValidRequest_ReturnsOkWithResults()
    {
        var searchServiceMock = new Mock<IConcertSearchService>();
        var request = new SearchRequest { Query = "rock" };
        var expectedResponse = new SearchResponse<ConcertSearchResult>(
            request,
            new List<ConcertSearchResult>
            {
                new() { Id = "1", Title = "Rock Night", Artist = "The Rockers" }
            },
            new List<SearchFacet>());
        searchServiceMock.Setup(s => s.SearchAsync(request)).ReturnsAsync(expectedResponse);
        var controller = CreateController(searchServiceMock);

        var result = await controller.SearchConcertsAsync(request);

        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Same(expectedResponse, okResult.Value);
    }

    [Fact]
    public async Task SearchConcertsAsync_ServiceThrows_ReturnsProblem()
    {
        var searchServiceMock = new Mock<IConcertSearchService>();
        var request = new SearchRequest { Query = "fail" };
        searchServiceMock.Setup(s => s.SearchAsync(request)).ThrowsAsync(new Exception("search failure"));
        var controller = CreateController(searchServiceMock);

        var result = await controller.SearchConcertsAsync(request);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, objectResult.StatusCode);
    }

    [Fact]
    public async Task SuggestConcertsAsync_ValidQuery_ReturnsOkWithSuggestions()
    {
        var searchServiceMock = new Mock<IConcertSearchService>();
        var expectedSuggestions = new List<string> { "Rock Night", "Rock Festival" };
        searchServiceMock.Setup(s => s.SuggestAsync("rock")).ReturnsAsync(expectedSuggestions);
        var controller = CreateController(searchServiceMock);

        var result = await controller.SuggestConcertsAsync("rock");

        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Same(expectedSuggestions, okResult.Value);
    }

    [Fact]
    public async Task SuggestConcertsAsync_EmptyQuery_ReturnsOkWithEmptyResults()
    {
        var searchServiceMock = new Mock<IConcertSearchService>();
        ICollection<string> emptySuggestions = new List<string>();
        searchServiceMock.Setup(s => s.SuggestAsync(string.Empty)).ReturnsAsync(emptySuggestions);
        var controller = CreateController(searchServiceMock);

        var result = await controller.SuggestConcertsAsync(string.Empty);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var suggestions = Assert.IsAssignableFrom<ICollection<string>>(okResult.Value);
        Assert.Empty(suggestions);
    }

    [Fact]
    public async Task SuggestConcertsAsync_ServiceThrows_ReturnsProblem()
    {
        var searchServiceMock = new Mock<IConcertSearchService>();
        searchServiceMock.Setup(s => s.SuggestAsync("error")).ThrowsAsync(new Exception("suggest failure"));
        var controller = CreateController(searchServiceMock);

        var result = await controller.SuggestConcertsAsync("error");

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, objectResult.StatusCode);
    }

    private static SearchController CreateController(Mock<IConcertSearchService> searchServiceMock)
    {
        return new SearchController(
            NullLogger<SearchController>.Instance,
            searchServiceMock.Object);
    }
}
