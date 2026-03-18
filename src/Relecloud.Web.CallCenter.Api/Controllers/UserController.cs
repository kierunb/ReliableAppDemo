using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Hybrid;
using Relecloud.Web.Api.Infrastructure;
using Relecloud.Web.Api.Services;
using Relecloud.Web.Models.ConcertContext;
using System.Net.Mime;

namespace Relecloud.Web.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class UserController : ControllerBase
    {
        private readonly ILogger<UserController> logger;
        private readonly HybridCache hybridCache;
        private readonly IConcertRepository concertRepository;

        public UserController(ILogger<UserController> logger, HybridCache hybridCache, IConcertRepository concertRepository)
        {
            this.logger = logger;
            this.hybridCache = hybridCache;
            this.concertRepository = concertRepository;
        }

        [HttpGet("{id}", Name = "GetUserById")]
        [Consumes(MediaTypeNames.Application.Json)]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(User))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetAsync(string id)
        {
            try
            {
                var user = await this.hybridCache.GetOrCreateAsync(
                    CacheKeys.BuildUserByIdCacheKey(id),
                    async cancellationToken => await this.concertRepository.GetUserByIdAsync(id),
                    options: new HybridCacheEntryOptions
                    {
                        Expiration = TimeSpan.FromMinutes(15),
                        LocalCacheExpiration = TimeSpan.FromMinutes(5)
                    },
                    tags: [CacheTags.Users],
                    cancellationToken: this.HttpContext.RequestAborted);

                if (user == null)
                {
                    return NotFound();
                }

                return Ok(user);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled exception from UserController.GetAsync");
                return Problem("Unable to GetAsync this user");
            }
        }

        [HttpPatch("", Name = "CreateOrUpdateUser")]
        [Consumes(MediaTypeNames.Application.Json)]
        [ProducesResponseType(StatusCodes.Status202Accepted)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> CreateOrUpdateUserAsync(User model)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return BadRequest();
                }

                await this.concertRepository.CreateOrUpdateUserAsync(model);
                await this.hybridCache.RemoveByTagAsync(CacheTags.Users, this.HttpContext.RequestAborted);

                return Accepted();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled exception from UserController.CreateOrUpdateUserAsync");
                return Problem("Unable to CreateOrUpdateUserAsync the user");
            }
        }
    }
}
