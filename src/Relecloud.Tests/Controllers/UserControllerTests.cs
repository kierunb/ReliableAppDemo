using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Relecloud.Web.Api.Controllers;
using Relecloud.Web.Api.Services;
using Relecloud.Web.Models.ConcertContext;

namespace Relecloud.Tests.Controllers
{
    public class UserControllerTests
    {
        [Fact]
        public async Task GetAsync_UserExists_ReturnsOkWithUser()
        {
            var user = new User
            {
                Id = "user-1",
                DisplayName = "Test User",
            };

            var repositoryMock = new Mock<IConcertRepository>();
            repositoryMock
                .Setup(repository => repository.GetUserByIdAsync("user-1"))
                .ReturnsAsync(user);

            var controller = new UserController(NullLogger<UserController>.Instance, repositoryMock.Object);

            var result = await controller.GetAsync("user-1");

            var okResult = Assert.IsType<OkObjectResult>(result);
            Assert.Same(user, okResult.Value);
        }

        [Fact]
        public async Task GetAsync_UserNotFound_ReturnsNotFound()
        {
            var repositoryMock = new Mock<IConcertRepository>();
            repositoryMock
                .Setup(repository => repository.GetUserByIdAsync("missing-user"))
                .ReturnsAsync((User?)null);

            var controller = new UserController(NullLogger<UserController>.Instance, repositoryMock.Object);

            var result = await controller.GetAsync("missing-user");

            Assert.IsType<NotFoundResult>(result);
        }

        [Fact]
        public async Task GetAsync_RepositoryThrows_ReturnsProblem()
        {
            var repositoryMock = new Mock<IConcertRepository>();
            repositoryMock
                .Setup(repository => repository.GetUserByIdAsync("user-1"))
                .ThrowsAsync(new Exception("Repository failure"));

            var controller = new UserController(NullLogger<UserController>.Instance, repositoryMock.Object);

            var result = await controller.GetAsync("user-1");

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(500, objectResult.StatusCode);
        }

        [Fact]
        public async Task CreateOrUpdateUserAsync_ValidModel_ReturnsAccepted()
        {
            var user = new User
            {
                Id = "user-1",
                DisplayName = "Updated User",
            };

            var repositoryMock = new Mock<IConcertRepository>();
            repositoryMock
                .Setup(repository => repository.CreateOrUpdateUserAsync(user))
                .ReturnsAsync(new UpdateResult { Success = true });

            var controller = new UserController(NullLogger<UserController>.Instance, repositoryMock.Object);

            var result = await controller.CreateOrUpdateUserAsync(user);

            Assert.IsType<AcceptedResult>(result);
        }

        [Fact]
        public async Task CreateOrUpdateUserAsync_InvalidModelState_ReturnsBadRequest()
        {
            var user = new User
            {
                Id = "user-1",
                DisplayName = "Invalid User",
            };

            var repositoryMock = new Mock<IConcertRepository>();
            var controller = new UserController(NullLogger<UserController>.Instance, repositoryMock.Object);
            controller.ModelState.AddModelError("DisplayName", "DisplayName is required");

            var result = await controller.CreateOrUpdateUserAsync(user);

            Assert.IsType<BadRequestResult>(result);
            repositoryMock.Verify(repository => repository.CreateOrUpdateUserAsync(It.IsAny<User>()), Times.Never);
        }

        [Fact]
        public async Task CreateOrUpdateUserAsync_RepositoryThrows_ReturnsProblem()
        {
            var user = new User
            {
                Id = "user-1",
                DisplayName = "Test User",
            };

            var repositoryMock = new Mock<IConcertRepository>();
            repositoryMock
                .Setup(repository => repository.CreateOrUpdateUserAsync(user))
                .ThrowsAsync(new Exception("Repository failure"));

            var controller = new UserController(NullLogger<UserController>.Instance, repositoryMock.Object);

            var result = await controller.CreateOrUpdateUserAsync(user);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(500, objectResult.StatusCode);
        }
    }
}
