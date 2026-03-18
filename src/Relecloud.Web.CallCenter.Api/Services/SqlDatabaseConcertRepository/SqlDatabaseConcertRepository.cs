using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Relecloud.Web.Api.Infrastructure;
using Relecloud.Web.Models.ConcertContext;

namespace Relecloud.Web.Api.Services.SqlDatabaseConcertRepository
{
    public class SqlDatabaseConcertRepository : IConcertRepository, IDisposable
    {
        private readonly ConcertDataContext database;
        private readonly HybridCache cache;
        private readonly ILogger<SqlDatabaseConcertRepository> logger;

        public SqlDatabaseConcertRepository(ConcertDataContext database, HybridCache cache, ILogger<SqlDatabaseConcertRepository> logger)
        {
            this.database = database;
            this.cache = cache;
            this.logger = logger;
        }

        public void Initialize()
        {
            this.database.Initialize();
        }

        public async Task<CreateResult> CreateConcertAsync(Concert newConcert)
        {
            database.Add(newConcert);
            await this.database.SaveChangesAsync();
            await this.cache.RemoveByTagAsync(CacheKeys.ConcertTag);
            await this.cache.RemoveByTagAsync(CacheKeys.SearchSuggestionTag);
            return CreateResult.SuccessResult(newConcert.Id);
        }

        public async Task<UpdateResult> UpdateConcertAsync(Concert existingConcert)
        {
            database.Update(existingConcert);
            await database.SaveChangesAsync();
            await this.cache.RemoveByTagAsync(CacheKeys.ConcertTag);
            await this.cache.RemoveByTagAsync(CacheKeys.SearchSuggestionTag);
            return UpdateResult.SuccessResult();
        }

        public async Task<DeleteResult> DeleteConcertAsync(int concertId)
        {
            var existingConcert = this.database.Concerts.SingleOrDefault(c => c.Id == concertId);
            if (existingConcert is not null)
            {
                database.Remove(existingConcert);
                await database.SaveChangesAsync();
                await this.cache.RemoveByTagAsync(CacheKeys.ConcertTag);
                await this.cache.RemoveByTagAsync(CacheKeys.SearchSuggestionTag);
            }

            return DeleteResult.SuccessResult();
        }

        public async Task<Concert?> GetConcertByIdAsync(int id)
        {
            var cacheKey = $"concert:id:{id}";
            bool isCacheMiss = false;
            var result = await this.cache.GetOrCreateAsync(
                cacheKey,
                async cancel =>
                {
                    isCacheMiss = true;
                    return await this.database.Concerts.AsNoTracking().Where(c => c.Id == id).SingleOrDefaultAsync(cancel);
                },
                new HybridCacheEntryOptions
                {
                    Expiration = CacheKeys.DefaultEntityTtl,
                    LocalCacheExpiration = CacheKeys.DefaultEntityTtl,
                },
                [CacheKeys.ConcertTag]);
            logger.LogDebug("Cache {Status} for key {CacheKey}", isCacheMiss ? "Miss" : "Hit", cacheKey);
            return result;
        }

        public async Task<ICollection<Concert>> GetConcertsByIdAsync(ICollection<int> ids)
        {
            var sortedIds = string.Join(",", ids.OrderBy(id => id));
            var cacheKey = $"concert:ids:{sortedIds}";
            bool isCacheMiss = false;
            var result = await this.cache.GetOrCreateAsync(
                cacheKey,
                async cancel =>
                {
                    isCacheMiss = true;
                    return await this.database.Concerts.AsNoTracking().Where(c => ids.Contains(c.Id)).ToListAsync(cancel);
                },
                new HybridCacheEntryOptions
                {
                    Expiration = CacheKeys.DefaultEntityTtl,
                    LocalCacheExpiration = CacheKeys.DefaultEntityTtl,
                },
                [CacheKeys.ConcertTag]);
            logger.LogDebug("Cache {Status} for key {CacheKey}", isCacheMiss ? "Miss" : "Hit", cacheKey);
            return result ?? [];
        }

        public async Task<ICollection<Concert>> GetUpcomingConcertsAsync(int count)
        {
            var cacheKey = $"concert:upcoming:{count}";
            bool isCacheMiss = false;
            var result = await this.cache.GetOrCreateAsync(
                cacheKey,
                async cancel =>
                {
                    isCacheMiss = true;
                    return await this.database.Concerts.AsNoTracking()
                        .Where(c => c.StartTime > DateTimeOffset.UtcNow && c.IsVisible)
                        .OrderBy(c => c.StartTime)
                        .Take(count)
                        .ToListAsync(cancel);
                },
                new HybridCacheEntryOptions
                {
                    Expiration = CacheKeys.UpcomingConcertsTtl,
                    LocalCacheExpiration = CacheKeys.UpcomingConcertsTtl,
                },
                [CacheKeys.ConcertTag]);
            logger.LogDebug("Cache {Status} for key {CacheKey}", isCacheMiss ? "Miss" : "Hit", cacheKey);
            return result ?? [];
        }

        public async Task<UpdateResult> CreateOrUpdateUserAsync(User user)
        {
            var dbUser = await this.database.Users.FindAsync(user.Id);
            if (dbUser is null)
            {
                dbUser = new User { Id = user.Id };
                this.database.Users.Add(dbUser);
            }
            dbUser.DisplayName = user.DisplayName;
            await this.database.SaveChangesAsync();
            await this.cache.RemoveByTagAsync(CacheKeys.UserTag);

            return UpdateResult.SuccessResult();
        }

        public async Task<int> GetCountForAllTicketsAsync(string userId)
        {
            var cacheKey = $"ticket:count:{userId}";
            bool isCacheMiss = false;
            var result = await this.cache.GetOrCreateAsync(
                cacheKey,
                async cancel =>
                {
                    isCacheMiss = true;
                    return await this.database.Tickets.CountAsync(t => t.UserId == userId, cancel);
                },
                new HybridCacheEntryOptions
                {
                    Expiration = CacheKeys.DefaultEntityTtl,
                    LocalCacheExpiration = CacheKeys.DefaultEntityTtl,
                },
                [CacheKeys.TicketTag]);
            logger.LogDebug("Cache {Status} for key {CacheKey}", isCacheMiss ? "Miss" : "Hit", cacheKey);
            return result;
        }

        public async Task<PagedResult<Ticket>> GetAllTicketsAsync(string userId, int skip, int take)
        {
            var cacheKey = $"ticket:user:{userId}:{skip}:{take}";
            bool isCacheMiss = false;
            var result = await this.cache.GetOrCreateAsync(
                cacheKey,
                async cancel =>
                {
                    isCacheMiss = true;
                    var pageOfData = await this.database.Tickets.AsNoTracking().Include(t => t.Concert).Where(t => t.UserId == userId)
                        .OrderByDescending(t => t.Id).Skip(skip).Take(take).ToListAsync(cancel);
                    var totalCount = await this.database.Tickets.Where(t => t.UserId == userId).CountAsync(cancel);
                    return new PagedResult<Ticket>(pageOfData, totalCount);
                },
                new HybridCacheEntryOptions
                {
                    Expiration = CacheKeys.DefaultEntityTtl,
                    LocalCacheExpiration = CacheKeys.DefaultEntityTtl,
                },
                [CacheKeys.TicketTag]);
            logger.LogDebug("Cache {Status} for key {CacheKey}", isCacheMiss ? "Miss" : "Hit", cacheKey);
            return result!;
        }

        public void Dispose()
        {
            if (this.database != null)
            {
                this.database.Dispose();
            }
        }

        public async Task<Ticket?> GetTicketByIdAsync(int id)
        {
            var cacheKey = $"ticket:id:{id}";
            bool isCacheMiss = false;
            var result = await this.cache.GetOrCreateAsync(
                cacheKey,
                async cancel =>
                {
                    isCacheMiss = true;
                    return await this.database.Tickets.AsNoTracking().Where(t => t.Id == id).SingleOrDefaultAsync(cancel);
                },
                new HybridCacheEntryOptions
                {
                    Expiration = CacheKeys.DefaultEntityTtl,
                    LocalCacheExpiration = CacheKeys.DefaultEntityTtl,
                },
                [CacheKeys.TicketTag]);
            logger.LogDebug("Cache {Status} for key {CacheKey}", isCacheMiss ? "Miss" : "Hit", cacheKey);
            return result;
        }

        public async Task<User?> GetUserByIdAsync(string id)
        {
            var cacheKey = $"user:id:{id}";
            bool isCacheMiss = false;
            var result = await this.cache.GetOrCreateAsync(
                cacheKey,
                async cancel =>
                {
                    isCacheMiss = true;
                    return await this.database.Users.AsNoTracking().Where(u => u.Id == id).SingleOrDefaultAsync(cancel);
                },
                new HybridCacheEntryOptions
                {
                    Expiration = CacheKeys.DefaultEntityTtl,
                    LocalCacheExpiration = CacheKeys.DefaultEntityTtl,
                },
                [CacheKeys.UserTag]);
            logger.LogDebug("Cache {Status} for key {CacheKey}", isCacheMiss ? "Miss" : "Hit", cacheKey);
            return result;
        }

        public async Task<Customer?> GetCustomerByEmailAsync(string email)
        {
            if (string.IsNullOrEmpty(email))
            {
                return null;
            }

            // assumes email address is stored as LowerCase
            return await this.database.Customers.AsNoTracking()
                .Where(u => u.Email == email.ToLower()).SingleOrDefaultAsync();
        }

        public async Task<CreateResult> CreateCustomerAsync(Customer newCustomer)
        {
            if (string.IsNullOrEmpty(newCustomer.Email))
            {
                throw new ArgumentNullException(nameof(newCustomer.Email));
            }

            var customer = await this.database.Customers
                .FirstOrDefaultAsync(c => c.Email == newCustomer.Email);
            if (customer == null)
            {
                customer = new Customer
                {
                    Id = newCustomer.Id,
                    Email = newCustomer.Email.ToLower(),
                    Name = newCustomer.Name,
                    Phone = newCustomer.Phone,
                };
                this.database.Customers.Add(customer);
                await this.database.SaveChangesAsync();
            }

            return CreateResult.SuccessResult(customer.Id);
        }
    }
}