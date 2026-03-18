namespace Relecloud.Web.Api.Infrastructure
{
    public static class CacheKeys
    {
        public const string ConcertIdServiceMap = "ConcertIdServiceMap";

        public static string BuildConcertByIdCacheKey(int concertId) => $"Concert_{concertId}";

        public static string BuildUpcomingConcertsCacheKey(int numberOfConcerts) => $"UpcomingConcerts_{numberOfConcerts}";

        public static string BuildConcertsByIdsCacheKey(ICollection<int> concertIds)
        {
            var normalizedIds = concertIds
                .Distinct()
                .OrderBy(id => id)
                .ToArray();

            return normalizedIds.Length == 0
                ? "ConcertsByIds_Empty"
                : $"ConcertsByIds_{string.Join('_', normalizedIds)}";
        }

        public static string BuildTicketByIdCacheKey(int ticketId) => $"Ticket_{ticketId}";

        public static string BuildTicketsForUserCacheKey(string userId, int skip, int take) => $"TicketsForUser_{userId}_{skip}_{take}";

        public static string BuildUserByIdCacheKey(string userId) => $"User_{userId}";

        public static string BuildTicketImageCacheKey(string imageName) => $"TicketImage_{imageName.Trim().ToLowerInvariant()}";

        public static string BuildSearchSuggestionsCacheKey(string query)
        {
            var normalizedQuery = string.IsNullOrWhiteSpace(query)
                ? "Empty"
                : query.Trim().ToLowerInvariant();

            return $"Suggest_{normalizedQuery}";
        }
    }

    public static class CacheTags
    {
        public const string Concerts = "concerts";
        public const string Tickets = "tickets";
        public const string Users = "users";
        public const string Images = "images";
        public const string Search = "search";
    }
}
