using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Relecloud.Web.CallCenter.Infrastructure;
using Relecloud.Web.CallCenter.ViewModels;
using Relecloud.Web.Models.Caching;
using Relecloud.Web.Models.ConcertContext;
using Relecloud.Web.Models.Services;

namespace Relecloud.Web.CallCenter.Controllers
{
    [Authorize]
    public class TicketController : Controller
    {
        #region Fields

        private readonly ILogger<TicketController> logger;
        private readonly IConcertContextService concertService;
        private readonly IGetEndpointCache cache;

        #endregion

        #region Constructors

        public TicketController(IConcertContextService concertService, IGetEndpointCache cache, ILogger<TicketController> logger)
        {
            this.concertService = concertService;
            this.cache = cache;
            this.logger = logger;
        }

        #endregion

        #region Index

        public async Task<IActionResult> Index(int currentPage)
        {
            try
            {
                var userId = this.User.GetUniqueId();
                var pagedResultModel = await this.cache.GetOrCreateAsync(
                    CacheKeys.Tickets(userId, currentPage),
                    async ct => await this.concertService.GetAllTicketsAsync(userId, currentPage * TicketViewModel.DefaultPageSize, TicketViewModel.DefaultPageSize),
                    absoluteExpiration: TimeSpan.FromMinutes(2),
                    tags: new[] { CacheKeys.TicketsTag(userId) });

                return View(new TicketViewModel
                {
                    CurrentPage = currentPage,
                    TotalCount = pagedResultModel?.TotalCount ?? 0,
                    Tickets = pagedResultModel?.PageOfData ?? new List<Ticket>()
                });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unable to retrieve upcoming concerts");
                return View();
            }
        }

        #endregion
    }
}