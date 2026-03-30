using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Relecloud.Web.Api.Controllers;
using Relecloud.Web.Api.Services;
using Relecloud.Web.Api.Services.TicketManagementService;
using Relecloud.Web.Models.ConcertContext;
using Relecloud.Web.Models.TicketManagement;

namespace Relecloud.Tests.Controllers;

public class ConcertControllerTests
{
    [Fact]
    public async Task GetAsync_ConcertExists_ReturnsOkWithConcert()
    {
        var concert = CreateConcert(1);
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(1)).ReturnsAsync(concert);

        var ticketServiceMock = new Mock<ITicketManagementService>();
        ticketServiceMock
            .Setup(x => x.CountAvailableTicketsAsync(1))
            .ReturnsAsync(new CountAvailableTicketsResult { CountOfAvailableTickets = 5, ErrorMessage = string.Empty });

        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.GetAsync(1);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var model = Assert.IsType<Concert>(okResult.Value);
        Assert.Equal(5, model.NumberOfTicketsForSale);
        Assert.Equal(1, model.Id);
    }

    [Fact]
    public async Task GetAsync_ConcertNotFound_ReturnsNotFound()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(10)).ReturnsAsync((Concert?)null);
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.GetAsync(10);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task GetAsync_RepositoryThrows_ReturnsProblem()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(It.IsAny<int>())).ThrowsAsync(new Exception("Repository failure"));
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.GetAsync(10);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, objectResult.StatusCode);
    }

    [Fact]
    public async Task GetAsync_TicketServiceReturnsError_ReturnsProblem()
    {
        var concert = CreateConcert(2);
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(2)).ReturnsAsync(concert);

        var ticketServiceMock = new Mock<ITicketManagementService>();
        ticketServiceMock
            .Setup(x => x.CountAvailableTicketsAsync(2))
            .ReturnsAsync(new CountAvailableTicketsResult { CountOfAvailableTickets = 0, ErrorMessage = "error" });

        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.GetAsync(2);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, objectResult.StatusCode);
    }

    [Fact]
    public async Task CreateAsync_ValidConcert_ReturnsCreatedAtRoute()
    {
        var model = CreateConcert(3, isVisible: false);
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock
            .Setup(x => x.CreateConcertAsync(model))
            .ReturnsAsync(new CreateResult { Success = true, NewId = 1 });

        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.CreateAsync(model);

        var createdResult = Assert.IsType<CreatedAtRouteResult>(result);
        Assert.Equal("GetConcertById", createdResult.RouteName);
        Assert.Equal(model, createdResult.Value);
        Assert.Equal(1, createdResult.RouteValues!["id"]);
    }

    [Fact]
    public async Task CreateAsync_InvalidModelState_ReturnsBadRequestWithErrors()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);
        controller.ModelState.AddModelError("Title", "Title is required");
        var model = CreateConcert(4, isVisible: false);

        var result = await controller.CreateAsync(model);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var payload = Assert.IsType<CreateResult>(badRequest.Value);
        Assert.False(payload.Success);
        Assert.NotNull(payload.ErrorMessages);
    }

    [Fact]
    public async Task CreateAsync_VisibleConcertWithNoTickets_ReturnsBadRequest()
    {
        var model = CreateConcert(5, isVisible: true);
        var repositoryMock = new Mock<IConcertRepository>();
        var ticketServiceMock = new Mock<ITicketManagementService>();
        ticketServiceMock
            .Setup(x => x.CountAvailableTicketsAsync(5))
            .ReturnsAsync(new CountAvailableTicketsResult { CountOfAvailableTickets = 0, ErrorMessage = string.Empty });

        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.CreateAsync(model);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var payload = Assert.IsType<CreateResult>(badRequest.Value);
        Assert.False(payload.Success);
    }

    [Fact]
    public async Task CreateAsync_RepositoryThrows_ReturnsProblem()
    {
        var model = CreateConcert(6, isVisible: false);
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.CreateConcertAsync(It.IsAny<Concert>())).ThrowsAsync(new Exception("Repository failure"));
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.CreateAsync(model);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, objectResult.StatusCode);
    }

    [Fact]
    public async Task UpdateAsync_ValidUpdate_ReturnsAccepted()
    {
        var model = CreateConcert(7, isVisible: false);
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(7)).ReturnsAsync(CreateConcert(7));
        repositoryMock.Setup(x => x.UpdateConcertAsync(model)).ReturnsAsync(new UpdateResult { Success = true });

        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.UpdateAsync(model);

        var accepted = Assert.IsType<AcceptedResult>(result);
        Assert.Equal(202, accepted.StatusCode);
        Assert.Equal(model, accepted.Value);
    }

    [Fact]
    public async Task UpdateAsync_ConcertNotFound_ReturnsNotFound()
    {
        var model = CreateConcert(8, isVisible: false);
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(8)).ReturnsAsync((Concert?)null);
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.UpdateAsync(model);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task UpdateAsync_InvalidModelState_ReturnsBadRequest()
    {
        var model = CreateConcert(9, isVisible: false);
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(9)).ReturnsAsync(CreateConcert(9));
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);
        controller.ModelState.AddModelError("Artist", "Artist is required");

        var result = await controller.UpdateAsync(model);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var payload = Assert.IsType<UpdateResult>(badRequest.Value);
        Assert.False(payload.Success);
    }

    [Fact]
    public async Task UpdateAsync_VisibleConcertChangingTicketCount_ReturnsBadRequest()
    {
        var model = CreateConcert(10, isVisible: true);
        model.NumberOfTicketsForSale = 10;

        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(10)).ReturnsAsync(CreateConcert(10));

        var ticketServiceMock = new Mock<ITicketManagementService>();
        ticketServiceMock
            .Setup(x => x.CountAvailableTicketsAsync(10))
            .ReturnsAsync(new CountAvailableTicketsResult { CountOfAvailableTickets = 5, ErrorMessage = string.Empty });

        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.UpdateAsync(model);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var payload = Assert.IsType<UpdateResult>(badRequest.Value);
        Assert.False(payload.Success);
    }

    [Fact]
    public async Task UpdateAsync_VisibleWithNoTicketsAvailable_ReturnsBadRequest()
    {
        var model = CreateConcert(11, isVisible: true);
        model.NumberOfTicketsForSale = 0;

        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(11)).ReturnsAsync(CreateConcert(11));

        var ticketServiceMock = new Mock<ITicketManagementService>();
        ticketServiceMock
            .Setup(x => x.CountAvailableTicketsAsync(11))
            .ReturnsAsync(new CountAvailableTicketsResult { CountOfAvailableTickets = 0, ErrorMessage = string.Empty });

        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.UpdateAsync(model);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var payload = Assert.IsType<UpdateResult>(badRequest.Value);
        Assert.False(payload.Success);
    }

    [Fact]
    public async Task UpdateAsync_RepositoryThrows_ReturnsProblem()
    {
        var model = CreateConcert(12, isVisible: false);
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(12)).ThrowsAsync(new Exception("Repository failure"));
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.UpdateAsync(model);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, objectResult.StatusCode);
    }

    [Fact]
    public async Task DeleteAsync_InvisibleConcertNoSoldTickets_ReturnsOk()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(13)).ReturnsAsync(CreateConcert(13, isVisible: false));
        repositoryMock.Setup(x => x.DeleteConcertAsync(13)).ReturnsAsync(new DeleteResult { Success = true });

        var ticketServiceMock = new Mock<ITicketManagementService>();
        ticketServiceMock
            .Setup(x => x.HaveTicketsBeenSoldAsync(13))
            .ReturnsAsync(new HaveTicketsBeenSoldResult { HaveTicketsBeenSold = false, ErrorMessage = string.Empty });

        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.DeleteAsync(13);

        Assert.IsType<OkResult>(result);
    }

    [Fact]
    public async Task DeleteAsync_ConcertNotFound_ReturnsNotFound()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(14)).ReturnsAsync((Concert?)null);
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.DeleteAsync(14);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task DeleteAsync_VisibleConcert_ReturnsBadRequest()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(15)).ReturnsAsync(CreateConcert(15, isVisible: true));
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.DeleteAsync(15);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var payload = Assert.IsType<DeleteResult>(badRequest.Value);
        Assert.False(payload.Success);
    }

    [Fact]
    public async Task DeleteAsync_TicketsSold_ReturnsBadRequest()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(16)).ReturnsAsync(CreateConcert(16, isVisible: false));

        var ticketServiceMock = new Mock<ITicketManagementService>();
        ticketServiceMock
            .Setup(x => x.HaveTicketsBeenSoldAsync(16))
            .ReturnsAsync(new HaveTicketsBeenSoldResult { HaveTicketsBeenSold = true, ErrorMessage = string.Empty });

        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.DeleteAsync(16);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var payload = Assert.IsType<DeleteResult>(badRequest.Value);
        Assert.False(payload.Success);
    }

    [Fact]
    public async Task DeleteAsync_RepositoryThrows_ReturnsProblem()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetConcertByIdAsync(17)).ThrowsAsync(new Exception("Repository failure"));
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);

        var result = await controller.DeleteAsync(17);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, objectResult.StatusCode);
    }

    [Fact]
    public async Task GetUpcomingConcertsAsync_DefaultCount_ReturnsAllConcerts()
    {
        var concerts = new List<Concert> { CreateConcert(1), CreateConcert(2), CreateConcert(3) };
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(x => x.GetUpcomingConcertsAsync(ConcertController.DefaultNumberOfConcerts)).ReturnsAsync(concerts);
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);

        var results = new List<Concert>();
        await foreach (var concert in controller.GetUpcomingConcertsAsync())
        {
            results.Add(concert);
        }

        Assert.Equal(concerts.Count, results.Count);
        Assert.Equal(concerts.Select(c => c.Id), results.Select(c => c.Id));
    }

    [Fact]
    public async Task GetConcertsByIdAsync_ValidJsonIds_ReturnsConcerts()
    {
        var concerts = new List<Concert> { CreateConcert(1), CreateConcert(2) };
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock
            .Setup(x => x.GetConcertsByIdAsync(It.Is<ICollection<int>>(ids => ids.Count == 2 && ids.Contains(1) && ids.Contains(2))))
            .ReturnsAsync(concerts);

        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);

        var results = new List<Concert>();
        await foreach (var concert in controller.GetConcertsByIdAsync("[1,2]"))
        {
            results.Add(concert);
        }

        Assert.Equal(2, results.Count);
        Assert.Equal(new[] { 1, 2 }, results.Select(x => x.Id).ToArray());
    }

    [Fact]
    public async Task GetConcertsByIdAsync_InvalidJson_ReturnsEmptyCollection()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock
            .Setup(x => x.GetConcertsByIdAsync(It.Is<ICollection<int>>(ids => ids.Count == 0)))
            .ReturnsAsync(new List<Concert>());

        var ticketServiceMock = new Mock<ITicketManagementService>();
        var controller = CreateController(ticketServiceMock, repositoryMock);

        var results = new List<Concert>();
        await foreach (var concert in controller.GetConcertsByIdAsync("invalid"))
        {
            results.Add(concert);
        }

        Assert.Empty(results);
    }

    private static ConcertController CreateController(
        Mock<ITicketManagementService> ticketServiceMock,
        Mock<IConcertRepository> repositoryMock)
    {
        return new ConcertController(
            NullLogger<ConcertController>.Instance,
            ticketServiceMock.Object,
            repositoryMock.Object);
    }

    private static Concert CreateConcert(int id, bool isVisible = false)
    {
        return new Concert
        {
            Id = id,
            IsVisible = isVisible,
            Title = $"Concert {id}",
            Artist = "Artist",
            Genre = "Genre",
            Location = "Location",
            Description = "Description",
            Price = 10
        };
    }
}
