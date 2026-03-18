namespace Relecloud.Web.Api.Infrastructure
{
    public static class CacheKeys
    {
        public const string UpcomingConcerts = "UpcomingConcerts";
        public const string ConcertIdServiceMap = "ConcertIdServiceMap";

        // HybridCache tag constants
        public const string ConcertTag = "concert";
        public const string TicketTag = "ticket";
        public const string UserTag = "user";
        public const string SearchSuggestionTag = "search-suggestion";

        // TTL constants
        public static readonly TimeSpan UpcomingConcertsTtl = TimeSpan.FromHours(1);
        public static readonly TimeSpan DefaultEntityTtl = TimeSpan.FromMinutes(10);
        public static readonly TimeSpan SearchSuggestionTtl = TimeSpan.FromMinutes(5);
    }
}
