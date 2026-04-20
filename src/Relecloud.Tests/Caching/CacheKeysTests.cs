using Relecloud.Web.Api.Infrastructure;

namespace Relecloud.Tests.Caching;

public class CacheKeysTests
{
    [Theory]
    [InlineData(1, "rc:v1:concerts:1")]
    [InlineData(42, "rc:v1:concerts:42")]
    [InlineData(int.MaxValue, "rc:v1:concerts:2147483647")]
    public void Concert_WithId_ReturnsExpectedKey(int id, string expected)
    {
        Assert.Equal(expected, CacheKeys.Concert(id));
    }

    [Theory]
    [InlineData("u1", 0, 10, "rc:v1:tickets:u1:0:10")]
    [InlineData("user-123", 20, 5, "rc:v1:tickets:user-123:20:5")]
    public void Tickets_WithUserAndPaging_ReturnsExpectedKey(string userId, int skip, int take, string expected)
    {
        Assert.Equal(expected, CacheKeys.Tickets(userId, skip, take));
    }

    [Theory]
    [InlineData("u1", "rc:v1:user:u1")]
    [InlineData("alice@example.com", "rc:v1:user:alice@example.com")]
    public void User_WithId_ReturnsExpectedKey(string id, string expected)
    {
        Assert.Equal(expected, CacheKeys.User(id));
    }

    [Fact]
    public void ConcertsTag_IsStableConstant()
    {
        Assert.Equal("concerts", CacheKeys.ConcertsTag);
    }

    [Fact]
    public void ConcertTag_WithId_ReturnsExpectedTag()
    {
        Assert.Equal("concert:42", CacheKeys.ConcertTag(42));
    }

    [Fact]
    public void TicketsTag_WithUserId_ReturnsExpectedTag()
    {
        Assert.Equal("tickets:u1", CacheKeys.TicketsTag("u1"));
    }

    [Fact]
    public void UserTag_WithId_ReturnsExpectedTag()
    {
        Assert.Equal("user:u1", CacheKeys.UserTag("u1"));
    }

    [Fact]
    public void TicketTag_WithId_ReturnsExpectedTag()
    {
        Assert.Equal("ticket:7", CacheKeys.TicketTag(7));
    }
}
