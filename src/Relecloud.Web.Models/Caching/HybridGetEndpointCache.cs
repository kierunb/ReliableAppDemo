using Microsoft.Extensions.Caching.Hybrid;

namespace Relecloud.Web.Models.Caching;

#pragma warning disable EXTEXP0018 // HybridCache is marked as experimental in 9.0.x.

public sealed class HybridGetEndpointCache : IGetEndpointCache
{
    private readonly HybridCache _cache;

    public HybridGetEndpointCache(HybridCache cache) => _cache = cache;

    public async ValueTask<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, ValueTask<T>> factory,
        TimeSpan? absoluteExpiration = null,
        IEnumerable<string>? tags = null,
        CancellationToken cancellationToken = default)
    {
        HybridCacheEntryOptions? options = null;
        if (absoluteExpiration is TimeSpan expiration)
        {
            options = new HybridCacheEntryOptions
            {
                Expiration = expiration,
                LocalCacheExpiration = expiration,
            };
        }

        var factoryInvoked = false;
        Func<CancellationToken, ValueTask<T>> wrappedFactory = ct =>
        {
            factoryInvoked = true;
            return factory(ct);
        };

        var value = await _cache.GetOrCreateAsync(
            key,
            wrappedFactory,
            options,
            tags,
            cancellationToken).ConfigureAwait(false);

        var tag = new KeyValuePair<string, object?>("cache.key.prefix", CacheTelemetry.GetKeyPrefixTag(key));
        if (factoryInvoked)
        {
            CacheTelemetry.Misses.Add(1, tag);
        }
        else
        {
            CacheTelemetry.Hits.Add(1, tag);
        }

        return value;
    }

    public ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
    {
        CacheTelemetry.Evictions.Add(1, new KeyValuePair<string, object?>("cache.eviction.kind", "tag"));
        return _cache.RemoveByTagAsync(tag, cancellationToken);
    }

    public ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        CacheTelemetry.Evictions.Add(
            1,
            new KeyValuePair<string, object?>("cache.eviction.kind", "key"),
            new KeyValuePair<string, object?>("cache.key.prefix", CacheTelemetry.GetKeyPrefixTag(key)));
        return _cache.RemoveAsync(key, cancellationToken);
    }
}

#pragma warning restore EXTEXP0018
