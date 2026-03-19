using Microsoft.ApplicationInsights;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging;
using Moq;
using Relecloud.Web.CallCenter.Controllers;
using Relecloud.Web.CallCenter.Services;
using Relecloud.Web.CallCenter.ViewModels;
using Relecloud.Web.Models.ConcertContext;
using Relecloud.Web.Models.Services;
using Relecloud.Web.Models.TicketManagement;
using Relecloud.Web.Models.TicketManagement.Payment;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

namespace Relecloud.Tests;

public class CartControllerTests : IDisposable
{
    private readonly Mock<IConcertContextService> mockConcertService;
    private readonly Mock<ITicketPurchaseService> mockTicketPurchaseService;
    private readonly Mock<ILogger<CartController>> mockLogger;
    private readonly TelemetryClient telemetryClient;
    private readonly CartController controller;
    private readonly MockHttpSession session;

    public CartControllerTests()
    {
        mockConcertService = new Mock<IConcertContextService>();
        mockTicketPurchaseService = new Mock<ITicketPurchaseService>();
        mockLogger = new Mock<ILogger<CartController>>();
        telemetryClient = new TelemetryClient(new TelemetryConfiguration());

        controller = new CartController(
            mockConcertService.Object,
            telemetryClient,
            mockLogger.Object,
            mockTicketPurchaseService.Object
        );

        session = new MockHttpSession();
        var httpContext = new DefaultHttpContext { Session = session };
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = httpContext
        };
        controller.TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());
    }

    public void Dispose()
    {
        telemetryClient.Flush();
    }

    #region Index

    [Fact]
    public async Task Index_EmptyCart_ReturnsViewWithEmptyCartViewModel()
    {
        var result = await controller.Index();

        var viewResult = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<CartViewModel>(viewResult.Model);
        Assert.Empty(model.Concerts);
        Assert.Equal(0, model.TotalTickets);
        Assert.Equal(0, model.TotalPrice);
    }

    [Fact]
    public async Task Index_CartHasItems_ReturnsViewWithPopulatedCartViewModel()
    {
        var concert = new Concert { Id = 1, Title = "Test Concert", Price = 50.0 };
        SetSessionCart(new Dictionary<int, int> { { 1, 2 } });
        mockConcertService.Setup(s => s.GetConcertsByIdAsync(It.IsAny<ICollection<int>>()))
            .ReturnsAsync(new List<Concert> { concert });

        var result = await controller.Index();

        var viewResult = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<CartViewModel>(viewResult.Model);
        Assert.Single(model.Concerts);
        Assert.Equal(2, model.TotalTickets);
        Assert.Equal(100.0, model.TotalPrice);
    }

    [Fact]
    public async Task Index_ServiceThrowsException_ReturnsViewWithNoModel()
    {
        SetSessionCart(new Dictionary<int, int> { { 1, 2 } });
        mockConcertService.Setup(s => s.GetConcertsByIdAsync(It.IsAny<ICollection<int>>()))
            .ThrowsAsync(new Exception("Service unavailable"));

        var result = await controller.Index();

        var viewResult = Assert.IsType<ViewResult>(result);
        Assert.Null(viewResult.Model);
    }

    #endregion

    #region Add (GET)

    [Fact]
    public async Task Add_ConcertExists_ReturnsViewWithConcert()
    {
        var concert = new Concert { Id = 5, Title = "Jazz Night" };
        mockConcertService.Setup(s => s.GetConcertByIdAsync(5)).ReturnsAsync(concert);

        var result = await controller.Add(5);

        var viewResult = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<Concert>(viewResult.Model);
        Assert.Equal("Jazz Night", model.Title);
    }

    [Fact]
    public async Task Add_ConcertDoesNotExist_ReturnsNotFound()
    {
        mockConcertService.Setup(s => s.GetConcertByIdAsync(999)).ReturnsAsync((Concert?)null);

        var result = await controller.Add(999);

        Assert.IsType<NotFoundResult>(result);
    }

    #endregion

    #region Add (POST)

    [Fact]
    public void AddPost_NewConcert_AddsItemToCartAndRedirectsToIndex()
    {
        var result = controller.Add(concertId: 10, count: 3);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(CartController.Index), redirect.ActionName);

        var cartData = GetSessionCart();
        Assert.True(cartData.ContainsKey(10));
        Assert.Equal(3, cartData[10]);
    }

    [Fact]
    public void AddPost_ExistingConcertInCart_IncrementsCount()
    {
        SetSessionCart(new Dictionary<int, int> { { 10, 2 } });

        var result = controller.Add(concertId: 10, count: 3);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(CartController.Index), redirect.ActionName);

        var cartData = GetSessionCart();
        Assert.Equal(5, cartData[10]);
    }

    [Fact]
    public void AddPost_InvalidModelState_DoesNotModifyCartAndRedirectsToIndex()
    {
        controller.ModelState.AddModelError("count", "Required");

        var result = controller.Add(concertId: 10, count: 1);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(CartController.Index), redirect.ActionName);

        var cartData = GetSessionCart();
        Assert.False(cartData.ContainsKey(10));
    }

    [Fact]
    public void AddPost_ZeroCount_ReturnsBadRequestAndDoesNotModifyCart()
    {
        var result = controller.Add(concertId: 10, count: 0);

        Assert.IsType<BadRequestObjectResult>(result);

        var cartData = GetSessionCart();
        Assert.False(cartData.ContainsKey(10));
    }

    [Fact]
    public void AddPost_NegativeCount_ReturnsBadRequestAndDoesNotModifyCart()
    {
        SetSessionCart(new Dictionary<int, int> { { 10, 5 } });

        var result = controller.Add(concertId: 10, count: -3);

        Assert.IsType<BadRequestObjectResult>(result);

        var cartData = GetSessionCart();
        Assert.Equal(5, cartData[10]);
    }

    [Theory]
    [InlineData(8, 3)]
    [InlineData(1, 11)]
    public void AddPost_ExceedsMaximumTicketLimitPerConcert_ReturnsBadRequestWithErrorMessage(int existingCount, int addCount)
    {
        if (existingCount > 0)
        {
            SetSessionCart(new Dictionary<int, int> { { 10, existingCount } });
        }

        var result = controller.Add(concertId: 10, count: addCount);

        Assert.IsType<BadRequestObjectResult>(result);

        var cartData = GetSessionCart();
        var expectedCount = existingCount > 0 ? existingCount : 0;
        Assert.Equal(expectedCount, cartData.ContainsKey(10) ? cartData[10] : 0);
    }

    #endregion

    #region Remove

    [Fact]
    public void Remove_ConcertInCart_RemovesItemAndRedirectsToIndex()
    {
        SetSessionCart(new Dictionary<int, int> { { 10, 2 }, { 20, 1 } });

        var result = controller.Remove(concertId: 10);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(CartController.Index), redirect.ActionName);

        var cartData = GetSessionCart();
        Assert.False(cartData.ContainsKey(10));
        Assert.True(cartData.ContainsKey(20));
    }

    [Fact]
    public void Remove_ConcertNotInCart_DoesNotThrowAndRedirectsToIndex()
    {
        SetSessionCart(new Dictionary<int, int> { { 20, 1 } });

        var result = controller.Remove(concertId: 999);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(CartController.Index), redirect.ActionName);

        var cartData = GetSessionCart();
        Assert.True(cartData.ContainsKey(20));
    }

    [Fact]
    public void Remove_InvalidModelState_DoesNotModifyCartAndRedirectsToIndex()
    {
        SetSessionCart(new Dictionary<int, int> { { 10, 2 } });
        controller.ModelState.AddModelError("concertId", "Required");

        var result = controller.Remove(concertId: 10);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(CartController.Index), redirect.ActionName);

        var cartData = GetSessionCart();
        Assert.True(cartData.ContainsKey(10));
    }

    #endregion

    #region Checkout (GET)

    [Fact]
    public async Task Checkout_EmptyCart_ReturnsViewWithCheckoutViewModelAndEmptyCart()
    {
        var result = await controller.Checkout();

        var viewResult = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<CheckoutViewModel>(viewResult.Model);
        Assert.NotNull(model.PaymentDetails);
        Assert.NotNull(model.Cart);
        Assert.Empty(model.Cart.Concerts);
    }

    [Fact]
    public async Task Checkout_CartHasItems_ReturnsViewWithCheckoutViewModelContainingCartItems()
    {
        var concert = new Concert { Id = 1, Title = "Rock Night", Price = 75.0 };
        SetSessionCart(new Dictionary<int, int> { { 1, 3 } });
        mockConcertService.Setup(s => s.GetConcertsByIdAsync(It.IsAny<ICollection<int>>()))
            .ReturnsAsync(new List<Concert> { concert });

        var result = await controller.Checkout();

        var viewResult = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<CheckoutViewModel>(viewResult.Model);
        Assert.NotNull(model.Cart);
        Assert.Single(model.Cart.Concerts);
        Assert.Equal(3, model.Cart.TotalTickets);
        Assert.Equal(225.0, model.Cart.TotalPrice);
    }

    #endregion

    #region CheckoutConfirmed (POST)

    [Fact]
    public async Task CheckoutConfirmed_NullModel_AddsModelErrorAndReturnsCheckoutView()
    {
        var result = await controller.CheckoutConfirmed(null!);

        var viewResult = Assert.IsType<ViewResult>(result);
        Assert.Equal(nameof(CartController.Checkout), viewResult.ViewName);
        Assert.True(controller.ModelState.ErrorCount > 0);
    }

    [Fact]
    public async Task CheckoutConfirmed_NullPaymentDetails_AddsModelErrorAndReturnsCheckoutView()
    {
        var model = new CheckoutViewModel { PaymentDetails = null };

        var result = await controller.CheckoutConfirmed(model);

        var viewResult = Assert.IsType<ViewResult>(result);
        Assert.Equal(nameof(CartController.Checkout), viewResult.ViewName);
        Assert.True(controller.ModelState.ErrorCount > 0);
    }

    [Fact]
    public async Task CheckoutConfirmed_SuccessfulPurchase_ClearsCartAndRedirectsToTicketIndex()
    {
        var concert = new Concert { Id = 1, Title = "Test", Price = 50.0 };
        SetSessionCart(new Dictionary<int, int> { { 1, 2 } });
        mockConcertService.Setup(s => s.GetConcertsByIdAsync(It.IsAny<ICollection<int>>()))
            .ReturnsAsync(new List<Concert> { concert });
        mockTicketPurchaseService.Setup(s => s.PurchaseTicketAsync(It.IsAny<PurchaseTicketsRequest>()))
            .ReturnsAsync(new PurchaseTicketsResult { Status = PurchaseTicketsResultStatus.Success });

        SetAuthenticatedUser("user-obj-id-123", "testuser@example.com");

        var model = new CheckoutViewModel { PaymentDetails = CreateValidPaymentDetails() };

        var result = await controller.CheckoutConfirmed(model);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(Index), redirect.ActionName);
        Assert.Equal("Ticket", redirect.ControllerName);

        var cartData = GetSessionCart();
        Assert.Empty(cartData);
    }

    [Fact]
    public async Task CheckoutConfirmed_SuccessfulPurchase_SendsCorrectConcertIdsAndCountsToPurchaseService()
    {
        var concert1 = new Concert { Id = 1, Title = "Concert A", Price = 50.0 };
        var concert2 = new Concert { Id = 2, Title = "Concert B", Price = 75.0 };
        SetSessionCart(new Dictionary<int, int> { { 1, 2 }, { 2, 3 } });
        mockConcertService.Setup(s => s.GetConcertsByIdAsync(It.IsAny<ICollection<int>>()))
            .ReturnsAsync(new List<Concert> { concert1, concert2 });

        PurchaseTicketsRequest? capturedRequest = null;
        mockTicketPurchaseService.Setup(s => s.PurchaseTicketAsync(It.IsAny<PurchaseTicketsRequest>()))
            .Callback<PurchaseTicketsRequest>(r => capturedRequest = r)
            .ReturnsAsync(new PurchaseTicketsResult { Status = PurchaseTicketsResultStatus.Success });

        SetAuthenticatedUser("user-obj-id-456", "buyer@example.com");

        var model = new CheckoutViewModel { PaymentDetails = CreateValidPaymentDetails() };

        await controller.CheckoutConfirmed(model);

        Assert.NotNull(capturedRequest);
        Assert.Equal("user-obj-id-456", capturedRequest.UserId);
        Assert.NotNull(capturedRequest.ConcertIdsAndTicketCounts);
        Assert.Equal(2, capturedRequest.ConcertIdsAndTicketCounts[1]);
        Assert.Equal(3, capturedRequest.ConcertIdsAndTicketCounts[2]);
    }

    [Fact]
    public async Task CheckoutConfirmed_EmptyCart_ReturnsBadRequestInsteadOfProcessingEmptyOrder()
    {
        SetAuthenticatedUser("user-obj-id-123", "testuser@example.com");

        var model = new CheckoutViewModel { PaymentDetails = CreateValidPaymentDetails() };

        var result = await controller.CheckoutConfirmed(model);

        var viewResult = Assert.IsType<ViewResult>(result);
        Assert.Equal(nameof(CartController.Checkout), viewResult.ViewName);
        Assert.True(controller.ModelState.ErrorCount > 0);
        mockTicketPurchaseService.Verify(s => s.PurchaseTicketAsync(It.IsAny<PurchaseTicketsRequest>()), Times.Never);
    }

    [Fact]
    public async Task CheckoutConfirmed_PurchaseFailsWithNullErrorMessages_AddsGenericErrorAndReturnsCheckoutView()
    {
        var concert = new Concert { Id = 1, Title = "Test", Price = 50.0 };
        SetSessionCart(new Dictionary<int, int> { { 1, 2 } });
        mockConcertService.Setup(s => s.GetConcertsByIdAsync(It.IsAny<ICollection<int>>()))
            .ReturnsAsync(new List<Concert> { concert });
        mockTicketPurchaseService.Setup(s => s.PurchaseTicketAsync(It.IsAny<PurchaseTicketsRequest>()))
            .ReturnsAsync(new PurchaseTicketsResult
            {
                Status = PurchaseTicketsResultStatus.UnableToProcess,
                ErrorMessages = null
            });

        SetAuthenticatedUser("user-obj-id-123", "testuser@example.com");

        var model = new CheckoutViewModel { PaymentDetails = CreateValidPaymentDetails() };

        var result = await controller.CheckoutConfirmed(model);

        var viewResult = Assert.IsType<ViewResult>(result);
        Assert.Equal(nameof(CartController.Checkout), viewResult.ViewName);
        Assert.True(controller.ModelState.ErrorCount > 0);
    }

    [Fact]
    public async Task CheckoutConfirmed_PurchaseFailsWithErrorMessages_AddsSpecificErrorsAndReturnsCheckoutView()
    {
        var concert = new Concert { Id = 1, Title = "Test", Price = 50.0 };
        SetSessionCart(new Dictionary<int, int> { { 1, 2 } });
        mockConcertService.Setup(s => s.GetConcertsByIdAsync(It.IsAny<ICollection<int>>()))
            .ReturnsAsync(new List<Concert> { concert });
        mockTicketPurchaseService.Setup(s => s.PurchaseTicketAsync(It.IsAny<PurchaseTicketsRequest>()))
            .ReturnsAsync(new PurchaseTicketsResult
            {
                Status = PurchaseTicketsResultStatus.NotEnoughTicketsRemaining,
                ErrorMessages = new Dictionary<string, IEnumerable<string>>
                {
                    { string.Empty, new[] { "Not enough tickets remaining" } }
                }
            });

        SetAuthenticatedUser("user-obj-id-123", "testuser@example.com");

        var model = new CheckoutViewModel { PaymentDetails = CreateValidPaymentDetails() };

        var result = await controller.CheckoutConfirmed(model);

        var viewResult = Assert.IsType<ViewResult>(result);
        Assert.Equal(nameof(CartController.Checkout), viewResult.ViewName);
        Assert.True(controller.ModelState.ErrorCount > 0);
    }

    [Fact]
    public async Task CheckoutConfirmed_ServiceThrowsException_AddsGenericErrorAndReturnsCheckoutView()
    {
        var concert = new Concert { Id = 1, Title = "Test", Price = 50.0 };
        SetSessionCart(new Dictionary<int, int> { { 1, 2 } });
        mockConcertService.Setup(s => s.GetConcertsByIdAsync(It.IsAny<ICollection<int>>()))
            .ReturnsAsync(new List<Concert> { concert });
        mockTicketPurchaseService.Setup(s => s.PurchaseTicketAsync(It.IsAny<PurchaseTicketsRequest>()))
            .ThrowsAsync(new Exception("Payment gateway timeout"));

        SetAuthenticatedUser("user-obj-id-123", "testuser@example.com");

        var model = new CheckoutViewModel { PaymentDetails = CreateValidPaymentDetails() };

        var result = await controller.CheckoutConfirmed(model);

        var viewResult = Assert.IsType<ViewResult>(result);
        Assert.Equal(nameof(CartController.Checkout), viewResult.ViewName);
        Assert.True(controller.ModelState.ErrorCount > 0);
    }

    [Fact]
    public async Task CheckoutConfirmed_InvalidModelState_DoesNotCallPurchaseServiceAndReturnsCheckoutView()
    {
        controller.ModelState.AddModelError("PaymentDetails.CardNumber", "Required");
        SetAuthenticatedUser("user-obj-id-123", "testuser@example.com");

        var model = new CheckoutViewModel { PaymentDetails = new PaymentDetails() };

        var result = await controller.CheckoutConfirmed(model);

        var viewResult = Assert.IsType<ViewResult>(result);
        Assert.Equal(nameof(CartController.Checkout), viewResult.ViewName);
        mockTicketPurchaseService.Verify(s => s.PurchaseTicketAsync(It.IsAny<PurchaseTicketsRequest>()), Times.Never);
    }

    #endregion

    #region Helper Methods

    private void SetSessionCart(Dictionary<int, int> cartData)
    {
        var json = JsonSerializer.Serialize<IDictionary<int, int>>(cartData);
        session.SetString(nameof(CartViewModel), json);
    }

    private IDictionary<int, int> GetSessionCart()
    {
        var json = session.GetString(nameof(CartViewModel));
        if (json is null)
        {
            return new Dictionary<int, int>();
        }
        return JsonSerializer.Deserialize<IDictionary<int, int>>(json) ?? new Dictionary<int, int>();
    }

    private void SetAuthenticatedUser(string objectId, string name)
    {
        var claims = new List<Claim>
        {
            new Claim("http://schemas.microsoft.com/identity/claims/objectidentifier", objectId),
            new Claim(ClaimTypes.Name, name)
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(identity);
    }

    private static PaymentDetails CreateValidPaymentDetails()
    {
        return new PaymentDetails
        {
            NameOnCard = "Test User",
            Name = "Test User",
            Email = "test@example.com",
            Phone = "1234567890",
            CardNumber = "4242424242424242",
            SecurityCode = "123",
            CardType = CardTypes.VISA,
            ExpirationMonthYear = "1227"
        };
    }

    #endregion
}

/// <summary>
/// Minimal ISession implementation for unit testing.
/// </summary>
internal class MockHttpSession : ISession
{
    private readonly Dictionary<string, byte[]> store = new();

    public string Id => Guid.NewGuid().ToString();
    public bool IsAvailable => true;
    public IEnumerable<string> Keys => store.Keys;

    public void Clear() => store.Clear();

    public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public void Remove(string key) => store.Remove(key);

    public void Set(string key, byte[] value) => store[key] = value;

    public bool TryGetValue(string key, out byte[] value) => store.TryGetValue(key, out value!);
}
