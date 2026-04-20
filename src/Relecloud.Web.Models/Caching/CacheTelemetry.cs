using System.Diagnostics.Metrics;

namespace Relecloud.Web.Models.Caching;

/// <summary>
/// Provides the <see cref="System.Diagnostics.Metrics.Meter"/> and counter instruments
/// that record cache hit, miss, and eviction telemetry for the GET endpoint cache.
/// </summary>
internal static class CacheTelemetry
{
    /// <summary>The OpenTelemetry meter name used for all GET endpoint cache instruments.</summary>
    public const string MeterName = "Relecloud.Cache";

    /// <summary>The shared <see cref="Meter"/> instance that owns the cache instruments.</summary>
    public static readonly Meter Meter = new(MeterName, "1.0.0");

    /// <summary>Counts the number of cache hits (factory delegate not invoked).</summary>
    public static readonly Counter<long> Hits = Meter.CreateCounter<long>("cache.hit");

    /// <summary>Counts the number of cache misses (factory delegate invoked to populate the entry).</summary>
    public static readonly Counter<long> Misses = Meter.CreateCounter<long>("cache.miss");

    /// <summary>Counts the number of cache evictions performed via key or tag removal.</summary>
    public static readonly Counter<long> Evictions = Meter.CreateCounter<long>("cache.eviction");

    /// <summary>
    /// Returns a bounded-cardinality prefix tag for the supplied cache <paramref name="key"/>.
    /// </summary>
    /// <remarks>
    /// Uses the first three colon-separated segments of the key (for example,
    /// <c>rc:v1:concerts</c>) so that high-cardinality identifiers (such as concert ids) are
    /// excluded from metric tags.
    /// </remarks>
    public static string GetKeyPrefixTag(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return string.Empty;
        }

        var firstColon = key.IndexOf(':');
        if (firstColon < 0)
        {
            return key;
        }

        var secondColon = key.IndexOf(':', firstColon + 1);
        if (secondColon < 0)
        {
            return key;
        }

        var thirdColon = key.IndexOf(':', secondColon + 1);
        if (thirdColon < 0)
        {
            return key;
        }

        return key.Substring(0, thirdColon);
    }
}
