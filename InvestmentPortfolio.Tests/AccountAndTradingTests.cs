// Назначение: Содержит настройки и метаданные «AccountAndTradingTests».
using InvestmentPortfolio.Data;
using InvestmentPortfolio.Models;
using InvestmentPortfolio.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InvestmentPortfolio.Tests;

public class AuthenticationServiceTests
{
    [Fact]
    public void Register_UserIsPersistedAndCanLoginFromAnotherContext()
    {
        using var connection = CreateOpenConnection();
        using (var context = CreateContext(connection))
        {
            context.Database.EnsureCreated();
            var session = new UserSession();
            var service = new AuthenticationService(context, session);

            var result = service.Register("alice", "secret1", "secret1");

            Assert.True(result.Success);
            Assert.Equal("alice", session.CurrentUser?.Username);
            var user = context.Users.Single();
            Assert.Equal(1_000_000m, user.CashBalance);
            Assert.NotEqual("secret1", user.PasswordHash);
            Assert.NotEmpty(user.PasswordSalt);
        }

        using (var context = CreateContext(connection))
        {
            var session = new UserSession();
            var service = new AuthenticationService(context, session);

            var result = service.Login("ALICE", "secret1");

            Assert.True(result.Success);
            Assert.Equal("alice", session.CurrentUser?.Username);
        }
    }

    [Fact]
    public void Login_BlockedUser_IsRejected()
    {
        using var connection = CreateOpenConnection();
        using var context = CreateContext(connection);
        context.Database.EnsureCreated();
        var session = new UserSession();
        var authentication = new AuthenticationService(context, session);
        authentication.Register("alice", "secret1", "secret1");
        var user = context.Users.Single();
        user.IsBlocked = true;
        context.SaveChanges();
        session.SignOut();

        var result = authentication.Login("alice", "secret1");

        Assert.False(result.Success);
        Assert.False(session.IsAuthenticated);
    }

    [Fact]
    public void ChangePassword_ChecksCurrentPasswordAndPersistsNewHash()
    {
        using var connection = CreateOpenConnection();
        using var context = CreateContext(connection);
        context.Database.EnsureCreated();
        var session = new UserSession();
        var service = new AuthenticationService(context, session);
        service.Register("alice", "secret1", "secret1");

        Assert.False(service.ChangePassword("wrong", "newsecret", "newsecret").Success);
        Assert.True(service.ChangePassword("secret1", "newsecret", "newsecret").Success);

        var newSession = new UserSession();
        var authentication = new AuthenticationService(context, newSession);
        Assert.False(authentication.Login("alice", "secret1").Success);
        Assert.True(authentication.Login("alice", "newsecret").Success);
    }

    [Fact]
    public void Register_PasswordLongerThan128Characters_IsRejected()
    {
        using var connection = CreateOpenConnection();
        using var context = CreateContext(connection);
        context.Database.EnsureCreated();
        var service = new AuthenticationService(context, new UserSession());

        var result = service.Register("alice", new string('x', 129), new string('x', 129));

        Assert.False(result.Success);
        Assert.Empty(context.Users);
    }

    [Fact]
    public void PasswordHasher_MalformedStoredValues_ReturnFalse()
    {
        Assert.False(PasswordHasher.Verify("secret", "not-base64", "not-base64"));
        Assert.False(PasswordHasher.Verify("secret", string.Empty, string.Empty));
    }

    [Fact]
    public async Task SeedAsync_CalledTwice_AlwaysKeepsSingleAdministrator()
    {
        using var connection = CreateOpenConnection();
        using var context = CreateContext(connection);
        await context.Database.EnsureCreatedAsync();

        await DatabaseSeeder.SeedAsync(context);
        await DatabaseSeeder.SeedAsync(context);

        var admin = Assert.Single(context.Users.Where(user => user.IsAdministrator));
        Assert.Equal("admin", admin.Username);
        Assert.True(PasswordHasher.Verify("admin123", admin.PasswordHash, admin.PasswordSalt));
        Assert.All(context.Transactions, transaction => Assert.Equal(admin.Id, transaction.UserId));
    }

    internal static SqliteConnection CreateOpenConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        return connection;
    }

    internal static InvestmentDbContext CreateContext(SqliteConnection connection) => new(
        new DbContextOptionsBuilder<InvestmentDbContext>().UseSqlite(connection).Options);

    internal static User CreateUser(string username, bool isAdministrator = false)
    {
        var (hash, salt) = PasswordHasher.HashPassword("secret1");
        return new User
        {
            Username = username,
            NormalizedUsername = username.ToUpperInvariant(),
            PasswordHash = hash,
            PasswordSalt = salt,
            IsAdministrator = isAdministrator,
            CreatedAt = DateTime.Now
        };
    }
}

public class UserManagementServiceTests
{
    [Fact]
    public void Administrator_CanCreateBlockAndResetPassword()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = AuthenticationServiceTests.CreateContext(connection);
        context.Database.EnsureCreated();
        var admin = AuthenticationServiceTests.CreateUser("admin", true);
        context.Users.Add(admin);
        context.SaveChanges();
        var adminSession = new UserSession();
        adminSession.SignIn(admin);
        var service = new UserManagementService(context, adminSession);

        Assert.True(service.CreateUser("alice", "secret1").Success);
        var user = context.Users.Single(item => item.Username == "alice");
        Assert.True(service.SetBlocked(user.Id, true).Success);
        Assert.True(service.ResetPassword(user.Id, "newsecret").Success);
        Assert.True(service.SetBlocked(user.Id, false).Success);

        var userSession = new UserSession();
        var authentication = new AuthenticationService(context, userSession);
        Assert.True(authentication.Login("alice", "newsecret").Success);
    }

    [Fact]
    public void Administrator_CannotDeleteBuiltInAdministratorOrUserWithOperations()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = AuthenticationServiceTests.CreateContext(connection);
        context.Database.EnsureCreated();
        var admin = AuthenticationServiceTests.CreateUser("admin", true);
        var user = AuthenticationServiceTests.CreateUser("alice");
        var asset = new Asset { Ticker = "SBER", Name = "Сбербанк" };
        context.Users.AddRange(admin, user);
        context.Assets.Add(asset);
        context.Transactions.Add(new InvestmentTransaction
        {
            User = user,
            Asset = asset,
            Type = TransactionType.Buy,
            Quantity = 1,
            Price = 100,
            Date = DateTime.Today
        });
        context.SaveChanges();
        var session = new UserSession();
        session.SignIn(admin);
        var service = new UserManagementService(context, session);

        Assert.False(service.DeleteUser(admin.Id).Success);
        Assert.False(service.DeleteUser(user.Id).Success);
        Assert.Equal(2, context.Users.Count());
    }
}
