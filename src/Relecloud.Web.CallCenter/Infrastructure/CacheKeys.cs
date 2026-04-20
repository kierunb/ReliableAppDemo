namespace Relecloud.Web.CallCenter.Infrastructure
{
    /// <summary>
    /// Frontend-local cache key and tag helpers for HybridCache and OutputCache entries.
    /// Mirrors the API project helpers (the frontend does not reference the API assembly).
    /// </summary>
    public static class CacheKeys
    {
        public const string Version = "v1";

        // Existing — kept for backwards compatibility.
        public const string UpcomingConcerts = "UpcomingConcerts";

        // Tags
        public const string ConcertsTag = "concerts";
        public static string ConcertTag(int id) => $"concert:{id}";
        public static string TicketsTag(string userId) => $"tickets:{userId}";

        // Keys
        public static string Concert(int id) => $"rc:{Version}:concerts:{id}";
        public static string ConcertList(int count) => $"rc:{Version}:concerts:upcoming:{count}";
        public static string Search(string normalizedRequest) => $"rc:{Version}:concerts:search:{normalizedRequest}";
        public static string Suggest(string normalizedQuery) => $"rc:{Version}:concerts:suggest:{normalizedQuery}";
        public static string Tickets(string userId, int page) => $"rc:{Version}:tickets:{userId}:{page}";
    }
}
