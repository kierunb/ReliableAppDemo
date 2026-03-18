namespace Relecloud.Web.Api.Infrastructure
{
    /// <summary>
    /// Defines cache key prefixes and tag constants for HybridCache entries.
    /// </summary>
    public static class CacheKeys
    {
        // Key prefixes
        public const string ConcertPrefix = "concert-";
        public const string UpcomingConcertsPrefix = "upcoming-concerts-";
        public const string TicketPrefix = "ticket-";
        public const string UserPrefix = "user-";
        public const string SuggestPrefix = "suggest-";

        // Tags for group invalidation
        public const string ConcertsTag = "concerts";
        public const string TicketsTag = "tickets";
        public const string UsersTag = "users";
        public const string SearchTag = "search";

        /// <summary>
        /// Gets a tag scoped to a specific user's tickets for targeted invalidation.
        /// </summary>
        /// <param name="userId">The user identifier.</param>
        /// <returns>A tag string for the user's tickets.</returns>
        public static string UserTicketsTag(string userId) => $"user-tickets-{userId}";
    }
}
