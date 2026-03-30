using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Relecloud.Web.Api.Controllers;
using Relecloud.Web.Api.Services;
using Relecloud.Web.Api.Services.PaymentGatewayService;
using Relecloud.Web.Api.Services.TicketManagementService;
using Relecloud.Web.Models.ConcertContext;
using Relecloud.Web.Models.Services;
using Relecloud.Web.Models.TicketManagement;
using Relecloud.Web.Models.TicketManagement.Payment;

namespace Relecloud.Tests.Controllers;

public class TicketControllerTests
{
    [Fact]
    public async Task GetAsync_TicketExists_ReturnsOkWithTicket()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var paymentServiceMock = new Mock<IPaymentGatewayService>();
        var ticket = new Ticket { Id = 1, UserId = "user-1", TicketNumber = "T-001" };

        repositoryMock.Setup(r => r.GetTicketByIdAsync(1)).ReturnsAsync(ticket);

        var controller = CreateController(repositoryMock, ticketServiceMock, paymentServiceMock);

        var result = await controller.GetAsync(1);

        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Same(ticket, okResult.Value);
    }

    [Fact]
    public async Task GetAsync_TicketNotFound_ReturnsNotFound()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        var controller = CreateController(repositoryMock, new Mock<ITicketManagementService>(), new Mock<IPaymentGatewayService>());

        repositoryMock.Setup(r => r.GetTicketByIdAsync(1)).ReturnsAsync((Ticket?)null);

        var result = await controller.GetAsync(1);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task GetAsync_RepositoryThrows_ReturnsProblem()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(r => r.GetTicketByIdAsync(It.IsAny<int>())).ThrowsAsync(new Exception("failure"));
        var controller = CreateController(repositoryMock, new Mock<ITicketManagementService>(), new Mock<IPaymentGatewayService>());

        var result = await controller.GetAsync(1);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, objectResult.StatusCode);
    }

    [Fact]
    public async Task GetAllTicketsAsync_ValidUser_ReturnsOkWithPagedResult()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        var expected = new PagedResult<Ticket>(
            new List<Ticket> { new() { Id = 1, UserId = "user-1", TicketNumber = "T-100" } },
            1);

        repositoryMock.Setup(r => r.GetAllTicketsAsync("user-1", 0, TicketController.DefaultNumberOfTickets))
            .ReturnsAsync(expected);

        var controller = CreateController(repositoryMock, new Mock<ITicketManagementService>(), new Mock<IPaymentGatewayService>());

        var result = await controller.GetAllTicketsAsync("user-1");

        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Same(expected, okResult.Value);
    }

    [Fact]
    public async Task GetAllTicketsAsync_RepositoryThrows_ReturnsProblem()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(r => r.GetAllTicketsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .ThrowsAsync(new Exception("failure"));
        var controller = CreateController(repositoryMock, new Mock<ITicketManagementService>(), new Mock<IPaymentGatewayService>());

        var result = await controller.GetAllTicketsAsync("user-1");

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, objectResult.StatusCode);
    }

    [Fact]
    public async Task PurchaseTicketsAsync_ValidRequest_ReturnsAccepted()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var paymentServiceMock = new Mock<IPaymentGatewayService>();
        var request = BuildValidPurchaseTicketsRequest();

        repositoryMock.Setup(r => r.CreateOrUpdateUserAsync(It.IsAny<User>()))
            .ReturnsAsync(new UpdateResult { Success = true });
        repositoryMock.Setup(r => r.GetConcertByIdAsync(1))
            .ReturnsAsync(new Concert { Id = 1, Price = 50 });
        paymentServiceMock.Setup(p => p.PreAuthPaymentAsync(It.IsAny<PreAuthPaymentRequest>()))
            .ReturnsAsync(new PreAuthPaymentResult { Status = PreAuthPaymentResultStatus.FundsOnHold, HoldCode = "hold-1" });
        repositoryMock.Setup(r => r.GetCustomerByEmailAsync(request.PaymentDetails!.Email))
            .ReturnsAsync((Customer?)null);
        repositoryMock.Setup(r => r.CreateCustomerAsync(It.IsAny<Customer>()))
            .ReturnsAsync(new CreateResult { Success = true, NewId = 10 });
        ticketServiceMock.Setup(t => t.ReserveTicketsAsync(1, request.UserId!, 2, 10))
            .ReturnsAsync(new ReserveTicketsResult { Status = ReserveTicketsResultStatus.Success, TicketNumbers = new List<string> { "T1", "T2" } });
        paymentServiceMock.Setup(p => p.CapturePaymentAsync(It.IsAny<CapturePaymentRequest>()))
            .ReturnsAsync(new CapturePaymentResult { Status = CapturePaymentResultStatus.CaptureSuccessful, ConfirmationNumber = "C1" });

        var controller = CreateController(repositoryMock, ticketServiceMock, paymentServiceMock);

        var result = await controller.PurchaseTicketsAsync(request);

        var acceptedResult = Assert.IsType<AcceptedResult>(result);
        var payload = Assert.IsType<PurchaseTicketsResult>(acceptedResult.Value);
        Assert.Equal(PurchaseTicketsResultStatus.Success, payload.Status);
    }

    [Fact]
    public async Task PurchaseTicketsAsync_InvalidModelState_ReturnsBadRequest()
    {
        var controller = CreateController(new Mock<IConcertRepository>(), new Mock<ITicketManagementService>(), new Mock<IPaymentGatewayService>());
        controller.ModelState.AddModelError("model", "invalid");
        var request = BuildValidPurchaseTicketsRequest();

        var result = await controller.PurchaseTicketsAsync(request);

        Assert.IsType<BadRequestResult>(result);
    }

    [Fact]
    public async Task PurchaseTicketsAsync_NullPaymentDetails_ReturnsBadRequest()
    {
        var controller = CreateController(new Mock<IConcertRepository>(), new Mock<ITicketManagementService>(), new Mock<IPaymentGatewayService>());
        var request = BuildValidPurchaseTicketsRequest();
        request.PaymentDetails = null;

        var result = await controller.PurchaseTicketsAsync(request);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task PurchaseTicketsAsync_NullConcertIds_ReturnsBadRequest()
    {
        var controller = CreateController(new Mock<IConcertRepository>(), new Mock<ITicketManagementService>(), new Mock<IPaymentGatewayService>());
        var request = BuildValidPurchaseTicketsRequest();
        request.ConcertIdsAndTicketCounts = null;

        var result = await controller.PurchaseTicketsAsync(request);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task PurchaseTicketsAsync_EmptyUserId_ReturnsBadRequest()
    {
        var controller = CreateController(new Mock<IConcertRepository>(), new Mock<ITicketManagementService>(), new Mock<IPaymentGatewayService>());
        var request = BuildValidPurchaseTicketsRequest();
        request.UserId = string.Empty;

        var result = await controller.PurchaseTicketsAsync(request);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task PurchaseTicketsAsync_PreAuthFails_ReturnsBadRequest()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        var paymentServiceMock = new Mock<IPaymentGatewayService>();
        var request = BuildValidPurchaseTicketsRequest();

        repositoryMock.Setup(r => r.CreateOrUpdateUserAsync(It.IsAny<User>()))
            .ReturnsAsync(new UpdateResult { Success = true });
        repositoryMock.Setup(r => r.GetConcertByIdAsync(1))
            .ReturnsAsync(new Concert { Id = 1, Price = 50 });
        paymentServiceMock.Setup(p => p.PreAuthPaymentAsync(It.IsAny<PreAuthPaymentRequest>()))
            .ReturnsAsync(new PreAuthPaymentResult { Status = PreAuthPaymentResultStatus.InsufficientFunds });

        var controller = CreateController(repositoryMock, new Mock<ITicketManagementService>(), paymentServiceMock);

        var result = await controller.PurchaseTicketsAsync(request);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task PurchaseTicketsAsync_ReserveTicketsFails_ReturnsBadRequest()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var paymentServiceMock = new Mock<IPaymentGatewayService>();
        var request = BuildValidPurchaseTicketsRequest();

        repositoryMock.Setup(r => r.CreateOrUpdateUserAsync(It.IsAny<User>()))
            .ReturnsAsync(new UpdateResult { Success = true });
        repositoryMock.Setup(r => r.GetConcertByIdAsync(1))
            .ReturnsAsync(new Concert { Id = 1, Price = 50 });
        paymentServiceMock.Setup(p => p.PreAuthPaymentAsync(It.IsAny<PreAuthPaymentRequest>()))
            .ReturnsAsync(new PreAuthPaymentResult { Status = PreAuthPaymentResultStatus.FundsOnHold, HoldCode = "hold-1" });
        repositoryMock.Setup(r => r.GetCustomerByEmailAsync(request.PaymentDetails!.Email))
            .ReturnsAsync(new Customer { Id = 5, Name = "Existing", Email = request.PaymentDetails.Email, Phone = request.PaymentDetails.Phone });
        ticketServiceMock.Setup(t => t.ReserveTicketsAsync(1, request.UserId!, 2, 5))
            .ReturnsAsync(new ReserveTicketsResult { Status = ReserveTicketsResultStatus.NotEnoughTicketsRemaining });

        var controller = CreateController(repositoryMock, ticketServiceMock, paymentServiceMock);

        var result = await controller.PurchaseTicketsAsync(request);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task PurchaseTicketsAsync_ExistingCustomer_UsesExistingCustomerId()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        var ticketServiceMock = new Mock<ITicketManagementService>();
        var paymentServiceMock = new Mock<IPaymentGatewayService>();
        var request = BuildValidPurchaseTicketsRequest();

        repositoryMock.Setup(r => r.CreateOrUpdateUserAsync(It.IsAny<User>()))
            .ReturnsAsync(new UpdateResult { Success = true });
        repositoryMock.Setup(r => r.GetConcertByIdAsync(1))
            .ReturnsAsync(new Concert { Id = 1, Price = 50 });
        paymentServiceMock.Setup(p => p.PreAuthPaymentAsync(It.IsAny<PreAuthPaymentRequest>()))
            .ReturnsAsync(new PreAuthPaymentResult { Status = PreAuthPaymentResultStatus.FundsOnHold, HoldCode = "hold-1" });
        repositoryMock.Setup(r => r.GetCustomerByEmailAsync(request.PaymentDetails!.Email))
            .ReturnsAsync(new Customer { Id = 5, Name = "Existing", Email = request.PaymentDetails.Email, Phone = request.PaymentDetails.Phone });
        ticketServiceMock.Setup(t => t.ReserveTicketsAsync(1, request.UserId!, 2, 5))
            .ReturnsAsync(new ReserveTicketsResult { Status = ReserveTicketsResultStatus.Success, TicketNumbers = new List<string> { "T1", "T2" } });
        paymentServiceMock.Setup(p => p.CapturePaymentAsync(It.IsAny<CapturePaymentRequest>()))
            .ReturnsAsync(new CapturePaymentResult { Status = CapturePaymentResultStatus.CaptureSuccessful, ConfirmationNumber = "C1" });

        var controller = CreateController(repositoryMock, ticketServiceMock, paymentServiceMock);

        var result = await controller.PurchaseTicketsAsync(request);

        Assert.IsType<AcceptedResult>(result);
        repositoryMock.Verify(r => r.CreateCustomerAsync(It.IsAny<Customer>()), Times.Never);
        ticketServiceMock.Verify(t => t.ReserveTicketsAsync(1, request.UserId!, 2, 5), Times.Once);
    }

    [Fact]
    public async Task PurchaseTicketsAsync_RepositoryThrows_ReturnsProblem()
    {
        var repositoryMock = new Mock<IConcertRepository>();
        repositoryMock.Setup(r => r.CreateOrUpdateUserAsync(It.IsAny<User>()))
            .ThrowsAsync(new Exception("failure"));
        var controller = CreateController(repositoryMock, new Mock<ITicketManagementService>(), new Mock<IPaymentGatewayService>());

        var result = await controller.PurchaseTicketsAsync(BuildValidPurchaseTicketsRequest());

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, objectResult.StatusCode);
    }

    private static TicketController CreateController(
        Mock<IConcertRepository> concertRepositoryMock,
        Mock<ITicketManagementService> ticketServiceMock,
        Mock<IPaymentGatewayService> paymentGatewayServiceMock)
    {
        return new TicketController(
            NullLogger<TicketController>.Instance,
            concertRepositoryMock.Object,
            ticketServiceMock.Object,
            paymentGatewayServiceMock.Object);
    }

    private static PurchaseTicketsRequest BuildValidPurchaseTicketsRequest()
    {
        return new PurchaseTicketsRequest
        {
            UserId = "user-1",
            PaymentDetails = new PaymentDetails
            {
                Name = "Jane Doe",
                NameOnCard = "Jane Doe",
                Email = "jane@example.com",
                Phone = "555-0101",
                CardNumber = "4111111111111111",
                SecurityCode = "123",
                ExpirationMonthYear = "12/30",
                CardType = CardTypes.VISA
            },
            ConcertIdsAndTicketCounts = new Dictionary<int, int>
            {
                { 1, 2 }
            }
        };
    }
}
