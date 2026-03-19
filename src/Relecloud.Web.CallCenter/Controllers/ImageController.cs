using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

using Relecloud.Web.CallCenter.Services;

namespace Relecloud.Web.CallCenter.Controllers;

[Route("webapi/[controller]")]
[ApiController]
public class ImageController : ControllerBase
{
    private readonly ITicketImageService ticketImageService;
    private readonly ILogger<ImageController> logger;

    public ImageController(ITicketImageService ticketImageService, ILogger<ImageController> logger)
    {
        this.ticketImageService = ticketImageService;
        this.logger = logger;
    }

    [HttpGet("{imageName}")]
    [Authorize]
    public async Task<IActionResult> GetTicketImage(string imageName)
    {
        if (string.IsNullOrWhiteSpace(imageName) ||
            imageName.Contains("..", StringComparison.Ordinal) ||
            imageName.Contains('/', StringComparison.Ordinal) ||
            imageName.Contains('\\', StringComparison.Ordinal) ||
            imageName.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return BadRequest("Invalid image name.");
        }

        try
        {
            var imageStream = await this.ticketImageService.GetTicketImagesAsync(imageName);

            var contentType = Path.GetExtension(imageName)?.ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".gif" => "image/gif",
                ".webp" => "image/webp",
                ".svg" => "image/svg+xml",
                _ => "application/octet-stream"
            };

            return File(imageStream, contentType);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unable to retrieve image: {ImageName}", imageName);
            return Problem("Unable to get the image");
        }
    }
}