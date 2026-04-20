using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Relecloud.Web.Api.Controllers;
using Relecloud.Web.Api.Services;
using Relecloud.Web.Api.Services.TicketManagementService;
using Relecloud.Web.Models.Caching;
using Relecloud.Web.Models.ConcertContext;
using Relecloud.Web.Models.Services;
using Relecloud.Web.Models.TicketManagement;

namespace Relecloud.Tests.Controllers;

#pragma warning disable EXTEXP0018 // HybridCache is marked as experimental in 9.0.x.

public class ConcertControllerCacheTests
{
    [Fact]
    public async Task GetAsync_CalledTwiceWithSameId_InvokesRepositoryOnce()
    {
        // Arrange
        var repository = new CountingConcertRepository(
            new Concert { Id = 42, Artist = "Test", Title = "Cached Concert" });
        var ticketService = new NoOpTicketManagementService();
        var cache = BuildHybridCache();

        var controller = new ConcertController(
            NullLogger<ConcertController>.Instance,
            ticketService,
            repository,
            cache);

        // Act
        var first = await controller.GetAsync(42, CancellationToken.None);
        var second = await controller.GetAsync(42, CancellationToken.None);

        // Assert
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(1, repository.GetConcertByIdCallCount);
    }

    private static HybridGetEndpointCache BuildHybridCache()
    {
        var services = new ServiceCollection();
        services.AddMemoryCache();
        services.AddHybridCache();
        var provider = services.BuildServiceProvider();
        return new HybridGetEndpointCache(provider.GetRequiredService<HybridCache>());
    }

    private sealed class CountingConcertRepository : IConcertRepository
    {
        private readonly Concert? _concert;

        public CountingConcertRepository(Concert? concert) => _concert = concert;

        public int GetConcertByIdCallCount { get; private set; }

        public Task<Concert?> GetConcertByIdAsync(int id)
        {
            GetConcertByIdCallCount++;
            return Task.FromResult(_concert);
        }

        public void Initialize() { }

        public Task<CreateResult> CreateConcertAsync(Concert newConcert) => throw new NotImplementedException();
        public Task<UpdateResult> UpdateConcertAsync(Concert model) => throw new NotImplementedException();
        public Task<DeleteResult> DeleteConcertAsync(int id) => throw new NotImplementedException();
        public Task<ICollection<Concert>> GetConcertsByIdAsync(ICollection<int> ids) => throw new NotImplementedException();
        public Task<ICollection<Concert>> GetUpcomingConcertsAsync(int count) => throw new NotImplementedException();
        public Task<Ticket?> GetTicketByIdAsync(int id) => throw new NotImplementedException();
        public Task<PagedResult<Ticket>> GetAllTicketsAsync(string userId, int skip, int take) => throw new NotImplementedException();
        public Task<UpdateResult> CreateOrUpdateUserAsync(User user) => throw new NotImplementedException();
        public Task<User?> GetUserByIdAsync(string id) => throw new NotImplementedException();
        public Task<CreateResult> CreateCustomerAsync(Customer newCustomer) => throw new NotImplementedException();
        public Task<Customer?> GetCustomerByEmailAsync(string email) => throw new NotImplementedException();
    }

    private sealed class NoOpTicketManagementService : ITicketManagementService
    {
        public Task<CountAvailableTicketsResult> CountAvailableTicketsAsync(int concertId)
            => Task.FromResult(new CountAvailableTicketsResult { CountOfAvailableTickets = 0 });

        public Task<HaveTicketsBeenSoldResult> HaveTicketsBeenSoldAsync(int concertId)
            => Task.FromResult(new HaveTicketsBeenSoldResult());

        public Task<ReserveTicketsResult> ReserveTicketsAsync(int concertId, string userId, int numberOfTickets, int customerId)
            => Task.FromResult(new ReserveTicketsResult());
    }
}

#pragma warning restore EXTEXP0018
