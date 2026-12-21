// Назначение: Создаёт начальные данные приложения в базе данных.
using InvestmentPortfolio.Models;
using InvestmentPortfolio.Services;
using Microsoft.EntityFrameworkCore;

namespace InvestmentPortfolio.Data;

public static class DatabaseSeeder
{
    public const string AdminUsername = "admin";
    public const string DefaultAdminPassword = "admin123";

    public static async Task SeedAsync(InvestmentDbContext context)
    {
        var admin = await context.Users.SingleOrDefaultAsync(
            user => user.NormalizedUsername == AdminUsername.ToUpperInvariant());
        if (admin is null)
        {
            var (hash, salt) = PasswordHasher.HashPassword(DefaultAdminPassword);
            admin = new User
            {
                Username = AdminUsername,
                NormalizedUsername = AdminUsername.ToUpperInvariant(),
                PasswordHash = hash,
                PasswordSalt = salt,
                IsAdministrator = true,
                CreatedAt = DateTime.Now
            };
            context.Users.Add(admin);
            await context.SaveChangesAsync();
        }
        else if (!admin.IsAdministrator || admin.IsBlocked)
        {
            admin.IsAdministrator = true;
            admin.IsBlocked = false;
            await context.SaveChangesAsync();
        }

        if (!await context.Assets.AnyAsync())
        {
            var assets = new List<Asset>
            {
                new() { Ticker = "SBER", Name = "Сбербанк", Type = AssetType.Stock, CurrentPrice = 305.40m },
                new() { Ticker = "LKOH", Name = "Лукойл", Type = AssetType.Stock, CurrentPrice = 7450m },
                new() { Ticker = "YDEX", Name = "Яндекс", Type = AssetType.Stock, CurrentPrice = 4320m },
                new() { Ticker = "SU26238RMFS4", Name = "ОФЗ 26238", Type = AssetType.Bond, CurrentPrice = 712.50m }
            };

            context.Assets.AddRange(assets);
            context.Transactions.AddRange(
                new InvestmentTransaction { UserId = admin.Id, Asset = assets[0], Type = TransactionType.Buy, Date = DateTime.Today.AddMonths(-4), Quantity = 20, Price = 268.30m, Commission = 5 },
                new InvestmentTransaction { UserId = admin.Id, Asset = assets[0], Type = TransactionType.Sell, Date = DateTime.Today.AddMonths(-1), Quantity = 4, Price = 296.10m, Commission = 2 },
                new InvestmentTransaction { UserId = admin.Id, Asset = assets[1], Type = TransactionType.Buy, Date = DateTime.Today.AddMonths(-3), Quantity = 2, Price = 6980m, Commission = 12 },
                new InvestmentTransaction { UserId = admin.Id, Asset = assets[2], Type = TransactionType.Buy, Date = DateTime.Today.AddMonths(-2), Quantity = 3, Price = 3890m, Commission = 8 },
                new InvestmentTransaction { UserId = admin.Id, Asset = assets[3], Type = TransactionType.Buy, Date = DateTime.Today.AddDays(-20), Quantity = 10, Price = 680m, Commission = 4 });

            await context.SaveChangesAsync();
        }

        if (await context.ExchangeOrders.AnyAsync())
        {
            return;
        }

        var tradableAssets = await context.Assets.Where(asset => asset.CurrentPrice > 0).ToListAsync();
        for (var index = 0; index < tradableAssets.Count; index++)
        {
            var asset = tradableAssets[index];
            var bidPrice = decimal.Round(asset.CurrentPrice * 0.99m, 2);
            var bidValue = 10 * bidPrice;
            if (bidValue + ExchangeRules.CalculateCommission(bidValue) <= context.GetAvailableCash(admin.Id))
            {
                context.ExchangeOrders.Add(new ExchangeOrder
                {
                    UserId = admin.Id,
                    AssetId = asset.Id,
                    Side = OrderSide.Buy,
                    Type = OrderType.Limit,
                    Quantity = 10,
                    RemainingQuantity = 10,
                    LimitPrice = bidPrice,
                    CreatedAt = DateTime.Now.AddSeconds(index * 2)
                });
                await context.SaveChangesAsync();
            }

            var askQuantity = decimal.Min(5, context.GetTradableQuantity(admin.Id, asset.Id));
            if (askQuantity > 0)
            {
                context.ExchangeOrders.Add(new ExchangeOrder
                {
                    UserId = admin.Id,
                    AssetId = asset.Id,
                    Side = OrderSide.Sell,
                    Type = OrderType.Limit,
                    Quantity = askQuantity,
                    RemainingQuantity = askQuantity,
                    LimitPrice = decimal.Round(asset.CurrentPrice * 1.01m, 2),
                    CreatedAt = DateTime.Now.AddSeconds(index * 2 + 1)
                });
                await context.SaveChangesAsync();
            }
        }
    }
}
