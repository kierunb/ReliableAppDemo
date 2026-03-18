using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Relecloud.Web.Api.Services.SqlDatabaseConcertRepository;
using Relecloud.Web.Models.ConcertContext;

namespace Relecloud.Tests;

public class HybridCacheUserRepositoryTests : IDisposable
{
    private readonly ServiceProvider serviceProvider;
    private readonly ConcertDataContext database;
    private readonly SqlDatabaseConcertRepository repository;

    public HybridCacheUserRepositoryTests()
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
    public async Task GetUserByIdAsync_CachePopulated_ReturnsCachedUser()
    {
        var user = new User { Id = "test-user-1", DisplayName = "Test User" };
        database.Users.Add(user);
        await database.SaveChangesAsync();

        var firstCall = await repository.GetUserByIdAsync("test-user-1");
        Assert.NotNull(firstCall);
        Assert.Equal("Test User", firstCall!.DisplayName);

        database.Users.RemoveRange(database.Users);
        await database.SaveChangesAsync();

        var secondCall = await repository.GetUserByIdAsync("test-user-1");
        Assert.NotNull(secondCall);
        Assert.Equal("Test User", secondCall!.DisplayName);
    }

    [Fact]
    public async Task CreateOrUpdateUserAsync_Succeeds_InvalidatesUserTag()
    {
        var user = new User { Id = "user-invalidate", DisplayName = "Original Name" };
        database.Users.Add(user);
        await database.SaveChangesAsync();

        var firstCall = await repository.GetUserByIdAsync("user-invalidate");
        Assert.Equal("Original Name", firstCall!.DisplayName);

        // Update user via repository (triggers cache invalidation)
        await repository.CreateOrUpdateUserAsync(new User { Id = "user-invalidate", DisplayName = "Updated Name" });

        var afterUpdate = await repository.GetUserByIdAsync("user-invalidate");
        Assert.Equal("Updated Name", afterUpdate!.DisplayName);
    }

    public void Dispose()
    {
        repository.Dispose();
        serviceProvider.Dispose();
    }
}
