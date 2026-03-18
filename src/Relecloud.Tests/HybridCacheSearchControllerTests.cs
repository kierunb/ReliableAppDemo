using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Relecloud.Web.Api.Controllers;
using Relecloud.Web.Models.Services;

namespace Relecloud.Tests;

public class HybridCacheSearchControllerTests : IDisposable
{
    private readonly ServiceProvider serviceProvider;
    private readonly SearchController controller;
    private readonly FakeConcertSearchService searchService;

    public HybridCacheSearchControllerTests()
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        services.AddDistributedMemoryCache();
        services.AddLogging();

        serviceProvider = services.BuildServiceProvider();
        var cache = serviceProvider.GetRequiredService<HybridCache>();
        var logger = serviceProvider.GetRequiredService<ILogger<SearchController>>();
        searchService = new FakeConcertSearchService();
        controller = new SearchController(logger, searchService, cache);
    }

    [Fact]
    public async Task SuggestConcertsAsync_CacheEmpty_CallsServiceAndCachesResult()
    {
        searchService.SuggestResults = ["Concert A", "Concert B"];

        var result = await controller.SuggestConcertsAsync("rock");

        var okResult = Assert.IsType<OkObjectResult>(result);
        var suggestions = Assert.IsAssignableFrom<ICollection<string>>(okResult.Value);
        Assert.Equal(2, suggestions.Count);
        Assert.Equal(1, searchService.SuggestCallCount);
    }

    [Fact]
    public async Task SuggestConcertsAsync_CachePopulated_ReturnsCachedSuggestions()
    {
        searchService.SuggestResults = ["Concert A", "Concert B"];

        await controller.SuggestConcertsAsync("jazz");
        Assert.Equal(1, searchService.SuggestCallCount);

        // Second call should use cache
        searchService.SuggestResults = ["Different Result"];
        var result = await controller.SuggestConcertsAsync("jazz");

        var okResult = Assert.IsType<OkObjectResult>(result);
        var suggestions = Assert.IsAssignableFrom<ICollection<string>>(okResult.Value);
        Assert.Equal(2, suggestions.Count);
        Assert.Contains("Concert A", suggestions);
        Assert.Equal(1, searchService.SuggestCallCount);
    }

    public void Dispose()
    {
        serviceProvider.Dispose();
    }

    private sealed class FakeConcertSearchService : IConcertSearchService
    {
        public ICollection<string> SuggestResults { get; set; } = [];
        public int SuggestCallCount { get; private set; }

        public Task<Relecloud.Web.Models.Search.SearchResponse<Relecloud.Web.Models.Search.ConcertSearchResult>> SearchAsync(Relecloud.Web.Models.Search.SearchRequest request)
        {
            throw new NotImplementedException();
        }

        public Task<ICollection<string>> SuggestAsync(string query)
        {
            SuggestCallCount++;
            return Task.FromResult(SuggestResults);
        }
    }
}
