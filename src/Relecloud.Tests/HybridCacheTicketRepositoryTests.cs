using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Relecloud.Web.Api.Services.SqlDatabaseConcertRepository;
using Relecloud.Web.Models.ConcertContext;

namespace Relecloud.Tests;

public class HybridCacheTicketRepositoryTests : IDisposable
{
    private readonly ServiceProvider serviceProvider;
    private readonly ConcertDataContext database;
    private readonly SqlDatabaseConcertRepository repository;

    public HybridCacheTicketRepositoryTests()
    {
        var services = new ServiceCollection();
        services.AddDbContext<ConcertDataContext>(options =>
            options.UseInMemoryDatabase($"TestDb_{Guid.NewGuid()}"));
        services.AddHybridCache();
        services.AddDistributedMemoryCache();
        services.AddLogging();

        serviceProvider = services.BuildServiceProvider();
        database = serviceProvider.GetRequiredService<ConcertDataContext>();
        var cache = serviceProvider.GetRequiredService<HybridCache>();
        var logger = serviceProvider.GetRequiredService<ILogger<SqlDatabaseConcertRepository>>();
        repository = new SqlDatabaseConcertRepository(database, cache, logger);
    }

    [Fact]
    public async Task GetTicketByIdAsync_CacheEmpty_QueriesDatabaseAndCaches()
    {
        var concert = new Concert
        {
            Title = "Ticket Concert",
            Artist = "Artist",
            Genre = "Pop",
            Location = "Venue",
            Description = "For tickets",
            StartTime = DateTimeOffset.UtcNow.AddDays(5),
            IsVisible = true,
            Price = 30.0
        };
        database.Concerts.Add(concert);
        await database.SaveChangesAsync();

        var ticket = new Ticket { ConcertId = concert.Id, UserId = "user-1", CustomerId = 0 };
        database.Tickets.Add(ticket);
        await database.SaveChangesAsync();
        var ticketId = ticket.Id;

        var firstCall = await repository.GetTicketByIdAsync(ticketId);
        Assert.NotNull(firstCall);

        database.Tickets.RemoveRange(database.Tickets);
        await database.SaveChangesAsync();

        var secondCall = await repository.GetTicketByIdAsync(ticketId);
        Assert.NotNull(secondCall);
        Assert.Equal(ticketId, secondCall!.Id);
    }

    [Fact]
    public async Task GetAllTicketsAsync_CachePopulated_ReturnsCachedTickets()
    {
        var concert = new Concert
        {
            Title = "Concert for All Tickets",
            Artist = "Artist",
            Genre = "Rock",
            Location = "Venue",
            Description = "For all tickets test",
            StartTime = DateTimeOffset.UtcNow.AddDays(10),
            IsVisible = true,
            Price = 50.0
        };
        database.Concerts.Add(concert);
        await database.SaveChangesAsync();

        database.Tickets.Add(new Ticket { ConcertId = concert.Id, UserId = "user-2", CustomerId = 0 });
        database.Tickets.Add(new Ticket { ConcertId = concert.Id, UserId = "user-2", CustomerId = 0 });
        await database.SaveChangesAsync();

        var firstCall = await repository.GetAllTicketsAsync("user-2", 0, 10);
        Assert.Equal(2, firstCall.TotalCount);

        database.Tickets.RemoveRange(database.Tickets);
        await database.SaveChangesAsync();

        var secondCall = await repository.GetAllTicketsAsync("user-2", 0, 10);
        Assert.Equal(2, secondCall.TotalCount);
    }

    public void Dispose()
    {
        repository.Dispose();
        serviceProvider.Dispose();
    }
}
