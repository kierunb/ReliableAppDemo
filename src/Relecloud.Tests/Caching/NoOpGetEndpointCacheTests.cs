using Relecloud.Web.Models.Caching;

namespace Relecloud.Tests.Caching;

public class NoOpGetEndpointCacheTests
{
    [Fact]
    public async Task GetOrCreateAsync_AlwaysInvokesFactory()
    {
        var cache = new NoOpGetEndpointCache();
        var invocationCount = 0;

        var first = await cache.GetOrCreateAsync<int>(
            "rc:v1:concerts:1",
            ct =>
            {
                invocationCount++;
                return ValueTask.FromResult(123);
            });

        var second = await cache.GetOrCreateAsync<int>(
            "rc:v1:concerts:1",
            ct =>
            {
                invocationCount++;
                return ValueTask.FromResult(123);
            });

        Assert.Equal(123, first);
        Assert.Equal(123, second);
        Assert.Equal(2, invocationCount);
    }

    [Fact]
    public async Task RemoveByTagAsync_CompletesWithoutThrowing()
    {
        var cache = new NoOpGetEndpointCache();

        await cache.RemoveByTagAsync("concerts");
    }

    [Fact]
    public async Task RemoveAsync_CompletesWithoutThrowing()
    {
        var cache = new NoOpGetEndpointCache();

        await cache.RemoveAsync("rc:v1:concerts:1");
    }
}
