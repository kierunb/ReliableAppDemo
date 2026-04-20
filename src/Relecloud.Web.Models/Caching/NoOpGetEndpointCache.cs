namespace Relecloud.Web.Models.Caching;

public sealed class NoOpGetEndpointCache : IGetEndpointCache
{
    public ValueTask<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, ValueTask<T>> factory,
        TimeSpan? absoluteExpiration = null,
        IEnumerable<string>? tags = null,
        CancellationToken cancellationToken = default)
        => factory(cancellationToken);

    public ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
        => ValueTask.CompletedTask;

    public ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default)
        => ValueTask.CompletedTask;
}
