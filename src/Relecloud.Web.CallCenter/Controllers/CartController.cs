using Microsoft.ApplicationInsights;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Relecloud.Web.CallCenter.Infrastructure;
using Relecloud.Web.CallCenter.Services;
using Relecloud.Web.CallCenter.ViewModels;
using Relecloud.Web.Models.ConcertContext;
using Relecloud.Web.Models.Services;
using Relecloud.Web.Models.TicketManagement;
using Relecloud.Web.Models.TicketManagement.Payment;

namespace Relecloud.Web.CallCenter.Controllers
{
    public class CartController : Controller
    {
        #region Fields

        private const int MaxTicketsPerConcert = 10;

        private readonly ITicketPurchaseService ticketPurchaseService;
        private readonly IConcertContextService concertService;
        private readonly TelemetryClient telemetryClient;
        private readonly ILogger<CartController> logger;

        #endregion

        #region Constructors

        public CartController(IConcertContextService concertService, TelemetryClient telemetry, ILogger<CartController> logger, ITicketPurchaseService ticketPurchaseService)
        {
            this.concertService = concertService;
            this.telemetryClient = telemetry;
            this.logger = logger;
            this.ticketPurchaseService = ticketPurchaseService;
        }

        #endregion

        #region Index

        public async Task<IActionResult> Index()
        {
            try
            {
                var model = await GetCartAsync();
                return View(model);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unable to show cart items");
                return View();
            }
        }

        #endregion

        #region Add

        public async Task<IActionResult> Add(int concertId)
        {
            var model = await concertService.GetConcertByIdAsync(concertId);
            if (model == null)
            {
                return NotFound();
            }
            return View(model);
        }

        [HttpPost]
        public IActionResult Add(int concertId, int count)
        {
            if (count <= 0)
            {
                return BadRequest("Ticket count must be greater than zero.");
            }

            if (!ModelState.IsValid)
            {
                return RedirectToAction(nameof(Index));
            }

            try
            {
                var cartData = GetCartData();
                cartData.TryGetValue(concertId, out var currentCount);

                if (currentCount + count > MaxTicketsPerConcert)
                {
                    return BadRequest($"Cannot exceed {MaxTicketsPerConcert} tickets per concert.");
                }

                cartData[concertId] = currentCount + count;
                SetCartData(cartData);
                telemetryClient.TrackEvent("AddToCart", new Dictionary<string, string>
                {
                    { "ConcertId", concertId.ToString() },
                    { "Count", count.ToString() }
                });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unable to add {ConcertId} to cart", concertId);
            }

            return RedirectToAction(nameof(Index));
        }

        #endregion

        #region Remove

        [HttpPost]
        public IActionResult Remove(int concertId)
        {
            if (!ModelState.IsValid)
            {
                return RedirectToAction(nameof(Index));
            }

            try
            {
                var cartData = GetCartData();
                cartData.Remove(concertId);
                SetCartData(cartData);
                telemetryClient.TrackEvent("RemoveFromCart", new Dictionary<string, string>
                {
                    { "ConcertId", concertId.ToString() }
                });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unable to remove {ConcertId} from cart", concertId);
            }

            return RedirectToAction(nameof(Index));
        }

        #endregion

        #region Checkout

        [Authorize]
        public async Task<IActionResult> Checkout()
        {
            var model = await GetCartAsync();
            return View(new CheckoutViewModel
            {
                PaymentDetails = new PaymentDetails(),
                Cart = model
            });
        }

        [Authorize]
        [HttpPost]
        [ActionName(nameof(Checkout))]
        public async Task<IActionResult> CheckoutConfirmed(CheckoutViewModel model)
        {
            try
            {
                if (model == null || model.PaymentDetails is null)
                {
                    ModelState.AddModelError(string.Empty, "Invalid form state data");
                    return View(nameof(Checkout), model);
                }

                if (!ModelState.IsValid)
                {
                    model.Cart = await GetCartAsync();
                    return View(nameof(Checkout), model);
                }

                var cartData = await GetCartAsync();
                if (!cartData.Concerts.Any())
                {
                    ModelState.AddModelError(string.Empty, "Your cart is empty.");
                    model.Cart = cartData;
                    return View(nameof(Checkout), model);
                }

                var purchaseResult = await ticketPurchaseService.PurchaseTicketAsync(new PurchaseTicketsRequest
                {
                    ConcertIdsAndTicketCounts = MapToSerializableDictionary(cartData.Concerts),
                    PaymentDetails = model.PaymentDetails,
                    UserId = User.GetUniqueId(),
                });

                if (purchaseResult.Status == PurchaseTicketsResultStatus.Success)
                {
                    SetCartData(new Dictionary<int, int>());
                    telemetryClient.TrackEvent("CheckoutCart");
                    return RedirectToAction(nameof(Index), "Ticket");
                }

                if (purchaseResult.ErrorMessages is null)
                {
                    ModelState.AddModelError(string.Empty, "We're sorry but the purchasing service is unavailable at this time.");
                }
                else
                {
                    ModelState.AddErrorMessages(purchaseResult.ErrorMessages);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unable to perform checkout for {UserName}", User.Identity!.Name);
                ModelState.AddModelError(string.Empty, "We're sorry for the inconvenience but there was an error while trying to process your order. Please try again later.");
            }

            model.Cart = await GetCartAsync();
            return View(nameof(Checkout), model);
        }

        private static IDictionary<int, int> MapToSerializableDictionary(IDictionary<Concert, int> cartData)
        {
            return cartData.ToDictionary(kvp => kvp.Key.Id, kvp => kvp.Value);
        }

        #endregion

        #region Helper Methods

        // The key is the concert ID, the value is the number of items in the cart.
        private IDictionary<int, int> GetCartData()
        {
            return HttpContext.Session.Get<IDictionary<int, int>>(nameof(CartViewModel)) ?? new Dictionary<int, int>();
        }

        private void SetCartData(IDictionary<int, int> data)
        {
            var activeItems = data.Where(item => item.Value > 0)
                .ToDictionary(item => item.Key, item => item.Value);
            HttpContext.Session.Set(nameof(CartViewModel), activeItems);
        }

        private async Task<CartViewModel> GetCartAsync()
        {
            var cartData = GetCartData();
            ICollection<Concert> concertsInCart = new List<Concert>();
            if (cartData.Count > 0)
            {
                concertsInCart = await concertService.GetConcertsByIdAsync(cartData.Keys);
            }

            var concertCartData = concertsInCart.ToDictionary(concert => concert, concert => cartData[concert.Id]);
            return new CartViewModel(concertCartData);
        }

        #endregion
    }
}