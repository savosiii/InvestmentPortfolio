using InvestmentPortfolio.Models;
using Microsoft.EntityFrameworkCore;

namespace InvestmentPortfolio.Data;

public static class DatabaseSeeder
{
    public static async Task SeedAsync(InvestmentDbContext context)
    {
        if (await context.Assets.AnyAsync())
        {
            return;
        }

        var assets = new List<Asset>
        {
            new() { Ticker = "SBER", Name = "Сбербанк", Type = AssetType.Stock, CurrentPrice = 305.40m },
            new() { Ticker = "LKOH", Name = "Лукойл", Type = AssetType.Stock, CurrentPrice = 7450m },
            new() { Ticker = "YDEX", Name = "Яндекс", Type = AssetType.Stock, CurrentPrice = 4320m },
            new() { Ticker = "SU26238RMFS4", Name = "ОФЗ 26238", Type = AssetType.Bond, CurrentPrice = 712.50m }
        };

        context.Assets.AddRange(assets);
        context.Transactions.AddRange(
            new InvestmentTransaction { Asset = assets[0], Type = TransactionType.Buy, Date = DateTime.Today.AddMonths(-4), Quantity = 20, Price = 268.30m, Commission = 5 },
            new InvestmentTransaction { Asset = assets[0], Type = TransactionType.Sell, Date = DateTime.Today.AddMonths(-1), Quantity = 4, Price = 296.10m, Commission = 2 },
            new InvestmentTransaction { Asset = assets[1], Type = TransactionType.Buy, Date = DateTime.Today.AddMonths(-3), Quantity = 2, Price = 6980m, Commission = 12 },
            new InvestmentTransaction { Asset = assets[2], Type = TransactionType.Buy, Date = DateTime.Today.AddMonths(-2), Quantity = 3, Price = 3890m, Commission = 8 },
            new InvestmentTransaction { Asset = assets[3], Type = TransactionType.Buy, Date = DateTime.Today.AddDays(-20), Quantity = 10, Price = 680m, Commission = 4 });

        await context.SaveChangesAsync();
    }
}
