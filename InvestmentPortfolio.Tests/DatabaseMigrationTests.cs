// Назначение: Содержит настройки и метаданные «DatabaseMigrationTests».
using InvestmentPortfolio.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace InvestmentPortfolio.Tests;

public class DatabaseMigrationTests
{
    [Fact]
    public async Task Migrate_FromInitialDatabase_PreservesTransactionsAndAssignsAdministrator()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = AuthenticationServiceTests.CreateContext(connection);
        await context.GetService<IMigrator>().MigrateAsync("20261211103922_InitialCreate");
        await context.Database.ExecuteSqlRawAsync(
            "INSERT INTO Assets (Ticker, Name, Type, Currency, CurrentPrice) VALUES ('OLD', 'Старый актив', 'Stock', 'RUB', 100)");
        await context.Database.ExecuteSqlRawAsync(
            "INSERT INTO Transactions (AssetId, Type, Date, Quantity, Price, Commission) VALUES (1, 'Buy', '2026-01-01', 3, 90, 0)");

        await context.Database.MigrateAsync();
        await DatabaseSeeder.SeedAsync(context);

        var admin = await context.Users.SingleAsync(user => user.IsAdministrator);
        var transaction = await context.Transactions.SingleAsync();
        Assert.Equal(admin.Id, transaction.UserId);
        Assert.Equal(3, transaction.Quantity);
        Assert.Equal(1_000_000m, admin.CashBalance);
        Assert.Equal(2, await context.ExchangeOrders.CountAsync());
        Assert.Equal(0, await context.PortfolioTargets.CountAsync());
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT \"notnull\" FROM pragma_table_info('Transactions') WHERE name = 'UserId'";
        Assert.Equal(1L, await command.ExecuteScalarAsync());
    }
}
