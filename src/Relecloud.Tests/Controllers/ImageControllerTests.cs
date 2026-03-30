using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Relecloud.Web.Api.Services.TicketManagementService;
using Relecloud.Web.Controllers;

namespace Relecloud.Tests.Controllers;

public class ImageControllerTests
{
    [Fact]
    public async Task GetTicketImage_ValidImageName_ReturnsFileResult()
    {
        var serviceMock = new Mock<ITicketImageService>();
        var stream = new MemoryStream(new byte[] { 0x01, 0x02, 0x03 });
        serviceMock.Setup(s => s.GetTicketImagesAsync("test-image.png")).ReturnsAsync(stream);
        var controller = CreateController(serviceMock);

        var result = await controller.GetTicketImage("test-image.png");

        var fileResult = Assert.IsType<FileStreamResult>(result);
        Assert.Equal("application/octet-stream", fileResult.ContentType);
    }

    [Fact]
    public async Task GetTicketImage_EmptyName_ReturnsBadRequest()
    {
        var controller = CreateController(new Mock<ITicketImageService>());

        var result = await controller.GetTicketImage(string.Empty);

        Assert.IsType<BadRequestResult>(result);
    }

    [Fact]
    public async Task GetTicketImage_ServiceThrows_ReturnsProblem()
    {
        var serviceMock = new Mock<ITicketImageService>();
        serviceMock.Setup(s => s.GetTicketImagesAsync(It.IsAny<string>())).ThrowsAsync(new Exception("storage failure"));
        var controller = CreateController(serviceMock);

        var result = await controller.GetTicketImage("missing-image.png");

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, objectResult.StatusCode);
    }

    private static ImageController CreateController(Mock<ITicketImageService> serviceMock)
    {
        return new ImageController(serviceMock.Object, NullLogger<ImageController>.Instance);
    }
}
