namespace Relecloud.Web.Api.Infrastructure
{
    public static class CacheKeys
    {
        public const string Version = "v1";

        // Existing — keep unchanged for repository-layer cache compatibility.
        public const string UpcomingConcerts = "UpcomingConcerts";
        public const string ConcertIdServiceMap = "ConcertIdServiceMap";

        // Tags
        public const string ConcertsTag = "concerts";
        public static string ConcertTag(int id) => $"concert:{id}";
        public static string TicketsTag(string userId) => $"tickets:{userId}";
        public static string TicketTag(int id) => $"ticket:{id}";
        public static string UserTag(string id) => $"user:{id}";

        // Keys
        public static string Concert(int id) => $"rc:{Version}:concerts:{id}";
        public static string ConcertsByIds(string normalizedIds) => $"rc:{Version}:concerts:byid:{normalizedIds}";
        public static string Ticket(int id) => $"rc:{Version}:ticket:{id}";
        public static string Tickets(string userId, int skip, int take) => $"rc:{Version}:tickets:{userId}:{skip}:{take}";
        public static string User(string id) => $"rc:{Version}:user:{id}";
        public static string Suggest(string normQ) => $"rc:{Version}:concerts:suggest:{normQ}";
    }
}

