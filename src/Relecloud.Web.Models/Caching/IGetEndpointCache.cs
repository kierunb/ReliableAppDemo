namespace Relecloud.Web.Models.Caching;

/// <summary>
/// Provides a thin abstraction over a hybrid cache used to memoize GET endpoint responses
/// in the Relecloud web and API projects.
/// </summary>
/// <remarks>
/// The abstraction enables the same conditional Mock-vs-real registration pattern used by other
/// services in the solution (a no-op implementation is used when caching is disabled, and a
/// <see cref="Microsoft.Extensions.Caching.Hybrid.HybridCache"/>-backed implementation is used otherwise).
/// </remarks>
public interface IGetEndpointCache
{
    /// <summary>
    /// Returns the value for the supplied <paramref name="key"/> from the cache, or invokes
    /// <paramref name="factory"/> to produce and cache the value when no entry is present.
    /// </summary>
    /// <typeparam name="T">The type of the cached value.</typeparam>
    /// <param name="key">The unique cache key for the entry.</param>
    /// <param name="factory">An asynchronous delegate that produces the value when the cache misses.</param>
    /// <param name="absoluteExpiration">
    /// Optional absolute expiration window for the cached entry. When <see langword="null"/> the
    /// implementation's default expiration is used.
    /// </param>
    /// <param name="tags">Optional tags used to group entries for bulk invalidation via <see cref="RemoveByTagAsync"/>.</param>
    /// <param name="cancellationToken">Token used to observe cancellation.</param>
    /// <returns>The cached or freshly produced value.</returns>
    ValueTask<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, ValueTask<T>> factory,
        TimeSpan? absoluteExpiration = null,
        IEnumerable<string>? tags = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes every cached entry that was stored with the supplied <paramref name="tag"/>.
    /// </summary>
    /// <param name="tag">The tag whose associated entries should be evicted.</param>
    /// <param name="cancellationToken">Token used to observe cancellation.</param>
    ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes the cached entry stored under the supplied <paramref name="key"/>, if any.
    /// </summary>
    /// <param name="key">The cache key whose entry should be evicted.</param>
    /// <param name="cancellationToken">Token used to observe cancellation.</param>
    ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default);
}
