using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Relecloud.Web.Api.Services.SqlDatabaseConcertRepository;
using Relecloud.Web.Models.ConcertContext;

namespace Relecloud.Tests;

public class HybridCacheConcertRepositoryTests : IDisposable
{
    private readonly ServiceProvider serviceProvider;
    private readonly ConcertDataContext database;
    private readonly SqlDatabaseConcertRepository repository;

    public HybridCacheConcertRepositoryTests()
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
    public async Task GetUpcomingConcertsAsync_CacheEmpty_QueriesDatabaseAndCachesResult()
    {
        database.Concerts.Add(new Concert
        {
            Title = "Test Concert",
            Artist = "Test Artist",
            Genre = "Rock",
            Location = "Test Venue",
            Description = "A test concert",
            StartTime = DateTimeOffset.UtcNow.AddDays(7),
            IsVisible = true,
            Price = 25.0
        });
        await database.SaveChangesAsync();

        var firstCall = await repository.GetUpcomingConcertsAsync(10);
        var secondCall = await repository.GetUpcomingConcertsAsync(10);

        Assert.Single(firstCall);
        Assert.Single(secondCall);
        Assert.Equal(firstCall.First().Title, secondCall.First().Title);
    }

    [Fact]
    public async Task GetUpcomingConcertsAsync_CachePopulated_ReturnsCachedData()
    {
        database.Concerts.Add(new Concert
        {
            Title = "Cached Concert",
            Artist = "Cached Artist",
            Genre = "Pop",
            Location = "Cache Venue",
            Description = "A cached concert",
            StartTime = DateTimeOffset.UtcNow.AddDays(3),
            IsVisible = true,
            Price = 50.0
        });
        await database.SaveChangesAsync();

        var firstCall = await repository.GetUpcomingConcertsAsync(10);
        Assert.Single(firstCall);

        // Remove from DB to prove second call uses cache
        database.Concerts.RemoveRange(database.Concerts);
        await database.SaveChangesAsync();

        var secondCall = await repository.GetUpcomingConcertsAsync(10);
        Assert.Single(secondCall);
        Assert.Equal("Cached Concert", secondCall.First().Title);
    }

    [Fact]
    public async Task GetConcertByIdAsync_CachePopulated_ReturnsCachedConcert()
    {
        var concert = new Concert
        {
            Title = "By ID Concert",
            Artist = "ID Artist",
            Genre = "Jazz",
            Location = "ID Venue",
            Description = "A by-id concert",
            StartTime = DateTimeOffset.UtcNow.AddDays(14),
            IsVisible = true,
            Price = 75.0
        };
        database.Concerts.Add(concert);
        await database.SaveChangesAsync();
        var id = concert.Id;

        var firstCall = await repository.GetConcertByIdAsync(id);
        Assert.NotNull(firstCall);

        database.Concerts.RemoveRange(database.Concerts);
        await database.SaveChangesAsync();

        var secondCall = await repository.GetConcertByIdAsync(id);
        Assert.NotNull(secondCall);
        Assert.Equal("By ID Concert", secondCall!.Title);
    }

    [Fact]
    public async Task GetConcertByIdAsync_ConcertUpdated_ReturnsFreshData()
    {
        var concert = new Concert
        {
            Title = "Original Title",
            Artist = "Artist",
            Genre = "Rock",
            Location = "Venue",
            Description = "Original",
            StartTime = DateTimeOffset.UtcNow.AddDays(7),
            IsVisible = true,
            Price = 30.0
        };
        database.Concerts.Add(concert);
        await database.SaveChangesAsync();
        var id = concert.Id;

        var firstCall = await repository.GetConcertByIdAsync(id);
        Assert.Equal("Original Title", firstCall!.Title);

        // Update the concert
        concert.Title = "Updated Title";
        await repository.UpdateConcertAsync(concert);

        var afterUpdate = await repository.GetConcertByIdAsync(id);
        Assert.Equal("Updated Title", afterUpdate!.Title);
    }

    [Fact]
    public async Task CreateConcertAsync_Succeeds_InvalidatesConcertTag()
    {
        database.Concerts.Add(new Concert
        {
            Title = "Pre-existing Concert",
            Artist = "Artist",
            Genre = "Pop",
            Location = "Venue",
            Description = "Pre-existing",
            StartTime = DateTimeOffset.UtcNow.AddDays(1),
            IsVisible = true,
            Price = 20.0
        });
        await database.SaveChangesAsync();

        var beforeCreate = await repository.GetUpcomingConcertsAsync(10);
        Assert.Single(beforeCreate);

        var newConcert = new Concert
        {
            Title = "Newly Created Concert",
            Artist = "New Artist",
            Genre = "Electronic",
            Location = "New Venue",
            Description = "Just added",
            StartTime = DateTimeOffset.UtcNow.AddDays(2),
            IsVisible = true,
            Price = 40.0
        };
        await repository.CreateConcertAsync(newConcert);

        var afterCreate = await repository.GetUpcomingConcertsAsync(10);
        Assert.Equal(2, afterCreate.Count);
    }

    public void Dispose()
    {
        repository.Dispose();
        serviceProvider.Dispose();
    }
}
