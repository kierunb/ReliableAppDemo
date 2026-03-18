using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Hybrid;
using Relecloud.Web.Api.Infrastructure;
using Relecloud.Web.Api.Services.TicketManagementService;

namespace Relecloud.Web.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ImageController : ControllerBase
    {
        private readonly ITicketImageService ticketImageService;
        private readonly HybridCache hybridCache;
        private readonly ILogger<ImageController> logger;

        public ImageController(ITicketImageService ticketImageService, HybridCache hybridCache, ILogger<ImageController> logger)
        {
            this.ticketImageService = ticketImageService;
            this.hybridCache = hybridCache;
            this.logger = logger;
        }

        [HttpGet("{imageName}")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(byte[]))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [Authorize]
        public async Task<IActionResult> GetTicketImage(string imageName)
        {
            try
            {
                if (string.IsNullOrEmpty(imageName))
                {
                    return BadRequest();
                }

                var imageBytes = await this.hybridCache.GetOrCreateAsync(
                    CacheKeys.BuildTicketImageCacheKey(imageName),
                    async cancellationToken =>
                    {
                        await using var imageStream = await this.ticketImageService.GetTicketImagesAsync(imageName);
                        await using var memoryStream = new MemoryStream();
                        await imageStream.CopyToAsync(memoryStream, cancellationToken);

                        return memoryStream.ToArray();
                    },
                    options: new HybridCacheEntryOptions
                    {
                        Expiration = TimeSpan.FromHours(1),
                        LocalCacheExpiration = TimeSpan.FromMinutes(15)
                    },
                    tags: [CacheTags.Images],
                    cancellationToken: this.HttpContext.RequestAborted);

                return File(imageBytes, "application/octet-stream");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, $"Unable to retrieve image {imageName}");
                return Problem("Unable to get the image");
            }
        }
    }
}