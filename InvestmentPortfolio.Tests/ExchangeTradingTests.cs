// Назначение: Содержит настройки и метаданные «ExchangeTradingTests».
using InvestmentPortfolio.Data;
using InvestmentPortfolio.Models;
using InvestmentPortfolio.Services;
using Xunit;

namespace InvestmentPortfolio.Tests;

public class ExchangeTradingTests
{
    [Fact]
    public async Task NewUser_CanBuyImmediatelyFromSeededOrderBook()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = CreateContext(connection);
        await DatabaseSeeder.SeedAsync(context);
        var session = new UserSession();
        var authentication = new AuthenticationService(context, session);
        Assert.True(authentication.Register("alice", "secret1", "secret1").Success);
        var service = new TradingService(context, session);
        var asset = context.Assets.Single(item => item.Ticker == "SBER");

        var result = service.PlaceOrder(asset.Id, OrderSide.Buy, OrderType.Market, 1);

        Assert.True(result.Success);
        var order = context.ExchangeOrders.Single(item => item.UserId == session.CurrentUser!.Id);
        Assert.Equal(OrderStatus.Filled, order.Status);
        Assert.Equal(308.45m, order.AveragePrice);
        Assert.Equal(1, context.GetAvailableQuantity(session.CurrentUser!.Id, asset.Id));
        Assert.Equal(999_691.40m, context.Users.Single(user => user.Id == session.CurrentUser.Id).CashBalance);
        Assert.Contains(context.Transactions, transaction => transaction.UserId == session.CurrentUser.Id
            && transaction.Type == TransactionType.Buy && transaction.OrderId == order.Id);
    }

    [Fact]
    public void AdminSellOrder_CanBeBoughtByAnotherUser_FromDifferentSessionAndContext()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        int adminId;
        int buyerId;
        int assetId;
        using (var setupContext = CreateContext(connection))
        {
            var admin = AuthenticationServiceTests.CreateUser("admin", true);
            var buyer = AuthenticationServiceTests.CreateUser("фыф");
            var asset = SeedAsset(setupContext, admin, 3);
            setupContext.Users.Add(buyer);
            setupContext.SaveChanges();
            adminId = admin.Id;
            buyerId = buyer.Id;
            assetId = asset.Id;
        }

        using (var adminContext = CreateContext(connection))
        {
            var adminSession = new UserSession();
            adminSession.SignIn(adminContext.Users.Single(user => user.Id == adminId));
            var adminTrading = new TradingService(adminContext, adminSession);

            var result = adminTrading.PlaceOrder(assetId, OrderSide.Sell, OrderType.Limit, 2, 120);

            Assert.True(result.Success);
        }

        using (var buyerContext = CreateContext(connection))
        {
            var buyerSession = new UserSession();
            buyerSession.SignIn(buyerContext.Users.Single(user => user.Id == buyerId));
            var buyerTrading = new TradingService(buyerContext, buyerSession);
            Assert.Contains(buyerContext.ExchangeOrders, order => order.UserId == adminId
                && order.AssetId == assetId && order.Side == OrderSide.Sell && order.IsActive);

            var result = buyerTrading.PlaceOrder(assetId, OrderSide.Buy, OrderType.Market, 2);

            Assert.True(result.Success);
            Assert.Equal(OrderStatus.Filled,
                buyerContext.ExchangeOrders.Single(order => order.UserId == buyerId).Status);
        }

        using var verificationContext = CreateContext(connection);
        Assert.Equal(2, verificationContext.GetAvailableQuantity(buyerId, assetId));
        Assert.Equal(1, verificationContext.GetAvailableQuantity(adminId, assetId));
        Assert.Equal(999_759.88m, verificationContext.Users.Single(user => user.Id == buyerId).CashBalance);
        Assert.Equal(1_000_239.88m, verificationContext.Users.Single(user => user.Id == adminId).CashBalance);
        var trades = verificationContext.Transactions.Where(transaction => transaction.TradeGroupId != null).ToList();
        Assert.Equal(2, trades.Count);
        Assert.Contains(trades, transaction => transaction.UserId == buyerId
            && transaction.CounterpartyUserId == adminId && transaction.Type == TransactionType.Buy);
        Assert.Contains(trades, transaction => transaction.UserId == adminId
            && transaction.CounterpartyUserId == buyerId && transaction.Type == TransactionType.Sell);
    }

    [Fact]
    public void LimitBuy_MatchesAskAtRestingPriceAndSettlesCashAndAssets()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = CreateContext(connection);
        var seller = AuthenticationServiceTests.CreateUser("seller");
        var buyer = AuthenticationServiceTests.CreateUser("buyer");
        var asset = SeedAsset(context, seller, 10);
        context.Users.Add(buyer);
        context.SaveChanges();
        var session = new UserSession();
        var service = new TradingService(context, session);

        session.SignIn(seller);
        Assert.True(service.PlaceOrder(asset.Id, OrderSide.Sell, OrderType.Limit, 4, 120).Success);
        session.SignIn(buyer);
        var result = service.PlaceOrder(asset.Id, OrderSide.Buy, OrderType.Limit, 4, 125);

        Assert.True(result.Success);
        Assert.All(context.ExchangeOrders, order => Assert.Equal(OrderStatus.Filled, order.Status));
        var operations = context.Transactions.Where(transaction => transaction.TradeGroupId != null).ToList();
        Assert.Equal(2, operations.Count);
        Assert.Single(operations.Select(transaction => transaction.TradeGroupId).Distinct());
        Assert.All(operations, transaction =>
        {
            Assert.Equal(120, transaction.Price);
            Assert.Equal(4, transaction.Quantity);
            Assert.Equal(0.24m, transaction.Commission);
            Assert.NotNull(transaction.OrderId);
        });
        Assert.Equal(999_519.76m, buyer.CashBalance);
        Assert.Equal(1_000_479.76m, seller.CashBalance);
        Assert.Equal(4, context.GetAvailableQuantity(buyer.Id, asset.Id));
        Assert.Equal(6, context.GetAvailableQuantity(seller.Id, asset.Id));
        Assert.Equal(120, asset.CurrentPrice);
    }

    [Fact]
    public void LimitOrders_AtSamePrice_MatchInTimePriority()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = CreateContext(connection);
        var firstSeller = AuthenticationServiceTests.CreateUser("first");
        var secondSeller = AuthenticationServiceTests.CreateUser("second");
        var buyer = AuthenticationServiceTests.CreateUser("buyer");
        var asset = SeedAsset(context, firstSeller, 5);
        context.Users.Add(secondSeller);
        context.Transactions.Add(new InvestmentTransaction
        {
            User = secondSeller,
            Asset = asset,
            Type = TransactionType.Buy,
            Quantity = 5,
            Price = 90,
            Date = DateTime.Today
        });
        context.Users.Add(buyer);
        context.SaveChanges();
        var session = new UserSession();
        var service = new TradingService(context, session);

        session.SignIn(firstSeller);
        service.PlaceOrder(asset.Id, OrderSide.Sell, OrderType.Limit, 5, 100);
        var firstOrderId = context.ExchangeOrders.Single().Id;
        session.SignIn(secondSeller);
        service.PlaceOrder(asset.Id, OrderSide.Sell, OrderType.Limit, 5, 100);
        var secondOrderId = context.ExchangeOrders.Single(order => order.Id != firstOrderId).Id;
        session.SignIn(buyer);
        service.PlaceOrder(asset.Id, OrderSide.Buy, OrderType.Limit, 3, 100);

        var firstOrder = context.ExchangeOrders.Single(order => order.Id == firstOrderId);
        var secondOrder = context.ExchangeOrders.Single(order => order.Id == secondOrderId);
        Assert.Equal(OrderStatus.PartiallyFilled, firstOrder.Status);
        Assert.Equal(2, firstOrder.RemainingQuantity);
        Assert.Equal(OrderStatus.Open, secondOrder.Status);
        Assert.Equal(5, secondOrder.RemainingQuantity);
        Assert.Equal(2, context.Transactions.Count(transaction => transaction.TradeGroupId != null));
    }

    [Fact]
    public void MarketBuy_TakesBestPriceBeforeEarlierExpensiveOrder()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = CreateContext(connection);
        var expensiveSeller = AuthenticationServiceTests.CreateUser("expensive");
        var bestSeller = AuthenticationServiceTests.CreateUser("best");
        var buyer = AuthenticationServiceTests.CreateUser("buyer");
        var asset = SeedAsset(context, expensiveSeller, 1);
        context.Users.Add(bestSeller);
        context.Transactions.Add(new InvestmentTransaction
        {
            User = bestSeller,
            Asset = asset,
            Type = TransactionType.Buy,
            Quantity = 1,
            Price = 90,
            Date = DateTime.Today
        });
        context.Users.Add(buyer);
        context.SaveChanges();
        var session = new UserSession();
        var service = new TradingService(context, session);

        session.SignIn(expensiveSeller);
        service.PlaceOrder(asset.Id, OrderSide.Sell, OrderType.Limit, 1, 101);
        var expensiveOrderId = context.ExchangeOrders.Single().Id;
        session.SignIn(bestSeller);
        service.PlaceOrder(asset.Id, OrderSide.Sell, OrderType.Limit, 1, 100);
        var bestOrderId = context.ExchangeOrders.Single(order => order.Id != expensiveOrderId).Id;
        session.SignIn(buyer);
        service.PlaceOrder(asset.Id, OrderSide.Buy, OrderType.Market, 1);

        Assert.Equal(OrderStatus.Open, context.ExchangeOrders.Single(order => order.Id == expensiveOrderId).Status);
        Assert.Equal(OrderStatus.Filled, context.ExchangeOrders.Single(order => order.Id == bestOrderId).Status);
        Assert.Equal(100, context.Transactions.Single(transaction => transaction.UserId == buyer.Id
            && transaction.TradeGroupId != null).Price);
    }

    [Fact]
    public void LimitBuy_PartialFillKeepsRemainderAndExactCashReserve()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = CreateContext(connection);
        var seller = AuthenticationServiceTests.CreateUser("seller");
        var buyer = AuthenticationServiceTests.CreateUser("buyer");
        var asset = SeedAsset(context, seller, 2);
        context.Users.Add(buyer);
        context.SaveChanges();
        var session = new UserSession();
        var service = new TradingService(context, session);

        session.SignIn(seller);
        service.PlaceOrder(asset.Id, OrderSide.Sell, OrderType.Limit, 2, 100);
        session.SignIn(buyer);
        service.PlaceOrder(asset.Id, OrderSide.Buy, OrderType.Limit, 5, 105);

        var buyOrder = context.ExchangeOrders.Single(order => order.Side == OrderSide.Buy);
        Assert.Equal(OrderStatus.PartiallyFilled, buyOrder.Status);
        Assert.Equal(2, buyOrder.ExecutedQuantity);
        Assert.Equal(3, buyOrder.RemainingQuantity);
        Assert.Equal(999_484.74m, context.GetAvailableCash(buyer.Id));

        var cancelResult = service.CancelOrder(buyOrder.Id);

        Assert.True(cancelResult.Success);
        Assert.Equal(OrderStatus.Cancelled, buyOrder.Status);
        Assert.Equal(999_799.90m, context.GetAvailableCash(buyer.Id));
    }

    [Fact]
    public void MarketBuy_SweepsLevelsAndCancelsUnfilledRemainder()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = CreateContext(connection);
        var firstSeller = AuthenticationServiceTests.CreateUser("first");
        var secondSeller = AuthenticationServiceTests.CreateUser("second");
        var buyer = AuthenticationServiceTests.CreateUser("buyer");
        var asset = SeedAsset(context, firstSeller, 2);
        context.Users.Add(secondSeller);
        context.Transactions.Add(new InvestmentTransaction
        {
            User = secondSeller,
            Asset = asset,
            Type = TransactionType.Buy,
            Quantity = 3,
            Price = 90,
            Date = DateTime.Today
        });
        context.Users.Add(buyer);
        context.SaveChanges();
        var session = new UserSession();
        var service = new TradingService(context, session);

        session.SignIn(firstSeller);
        service.PlaceOrder(asset.Id, OrderSide.Sell, OrderType.Limit, 2, 100);
        session.SignIn(secondSeller);
        service.PlaceOrder(asset.Id, OrderSide.Sell, OrderType.Limit, 3, 101);
        session.SignIn(buyer);
        var result = service.PlaceOrder(asset.Id, OrderSide.Buy, OrderType.Market, 7);

        Assert.True(result.Success);
        var marketOrder = context.ExchangeOrders.Single(order => order.Type == OrderType.Market);
        Assert.Equal(OrderStatus.Cancelled, marketOrder.Status);
        Assert.Equal(5, marketOrder.ExecutedQuantity);
        Assert.Equal(2, marketOrder.RemainingQuantity);
        Assert.Equal(100.60m, marketOrder.AveragePrice);
        Assert.Equal(0.25m, marketOrder.CommissionPaid);
        Assert.Equal(999_496.75m, buyer.CashBalance);
        Assert.Equal(4, context.Transactions.Count(transaction => transaction.TradeGroupId != null));
    }

    [Fact]
    public void SellAboveUnreservedBalance_IsRejected()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = CreateContext(connection);
        var seller = AuthenticationServiceTests.CreateUser("seller");
        var asset = SeedAsset(context, seller, 2);
        var session = new UserSession();
        session.SignIn(seller);
        var service = new TradingService(context, session);

        var result = service.PlaceOrder(asset.Id, OrderSide.Sell, OrderType.Limit, 3, 100);

        Assert.False(result.Success);
        Assert.Empty(context.ExchangeOrders);
        Assert.Equal(2, context.GetAvailableQuantity(seller.Id, asset.Id));
    }

    [Fact]
    public void SecondBuy_CannotSpendCashReservedByFirstOrder()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = CreateContext(connection);
        var buyer = AuthenticationServiceTests.CreateUser("buyer");
        var asset = SeedAsset(context, buyer, 0);
        buyer.CashBalance = 1_000;
        context.SaveChanges();
        var session = new UserSession();
        session.SignIn(buyer);
        var service = new TradingService(context, session);

        Assert.True(service.PlaceOrder(asset.Id, OrderSide.Buy, OrderType.Limit, 6, 100).Success);
        var result = service.PlaceOrder(asset.Id, OrderSide.Buy, OrderType.Limit, 5, 100);

        Assert.False(result.Success);
        Assert.Single(context.ExchangeOrders);
        Assert.Equal(399.70m, context.GetAvailableCash(buyer.Id));
    }

    [Fact]
    public void OppositeOrderFromSameUser_DoesNotExecuteAgainstItself()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = CreateContext(connection);
        var user = AuthenticationServiceTests.CreateUser("trader");
        var asset = SeedAsset(context, user, 1);
        var session = new UserSession();
        session.SignIn(user);
        var service = new TradingService(context, session);

        service.PlaceOrder(asset.Id, OrderSide.Sell, OrderType.Limit, 1, 100);
        service.PlaceOrder(asset.Id, OrderSide.Buy, OrderType.Limit, 1, 110);

        Assert.All(context.ExchangeOrders, order => Assert.Equal(OrderStatus.Open, order.Status));
        Assert.DoesNotContain(context.Transactions, transaction => transaction.TradeGroupId != null);
        Assert.Equal(0, context.GetTradableQuantity(user.Id, asset.Id));
        Assert.Equal(999_889.94m, context.GetAvailableCash(user.Id));
    }

    [Fact]
    public void MarketBuy_WithLimitedCash_PartiallyFillsBestAskBeforeWorsePrice()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = CreateContext(connection);
        var largeSeller = AuthenticationServiceTests.CreateUser("largeSeller");
        var smallSeller = AuthenticationServiceTests.CreateUser("smallSeller");
        var buyer = AuthenticationServiceTests.CreateUser("buyer");
        buyer.CashBalance = 1_500m;
        var asset = SeedAsset(context, largeSeller, 100);
        context.Users.AddRange(smallSeller, buyer);
        context.Transactions.Add(new InvestmentTransaction
        {
            User = smallSeller,
            Asset = asset,
            Type = TransactionType.Buy,
            Quantity = 10,
            Price = 90,
            Date = DateTime.Today
        });
        context.SaveChanges();
        var session = new UserSession();
        var service = new TradingService(context, session);

        session.SignIn(largeSeller);
        Assert.True(service.PlaceOrder(asset.Id, OrderSide.Sell, OrderType.Limit, 100, 100).Success);
        session.SignIn(smallSeller);
        Assert.True(service.PlaceOrder(asset.Id, OrderSide.Sell, OrderType.Limit, 10, 101).Success);

        session.SignIn(buyer);
        var result = service.PlaceOrder(asset.Id, OrderSide.Buy, OrderType.Market, 20);

        Assert.True(result.Success);
        var buyerTrade = Assert.Single(context.Transactions.Where(transaction =>
            transaction.UserId == buyer.Id && transaction.TradeGroupId != null));
        Assert.Equal(100m, buyerTrade.Price);
        Assert.InRange(buyerTrade.Quantity, 0.000001m, 19.999999m);
        Assert.Equal(100m - buyerTrade.Quantity,
            context.ExchangeOrders.Single(order => order.UserId == largeSeller.Id).RemainingQuantity);
        var worseAsk = context.ExchangeOrders.Single(order => order.UserId == smallSeller.Id);
        Assert.Equal(OrderStatus.Open, worseAsk.Status);
        Assert.Equal(10m, worseAsk.RemainingQuantity);
        Assert.InRange(buyer.CashBalance, 0m, 100m);
    }

    [Fact]
    public void MarketBuy_WithoutLiquidity_ReturnsErrorAndCancelsOrder()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = CreateContext(connection);
        var buyer = AuthenticationServiceTests.CreateUser("buyer");
        var asset = SeedAsset(context, buyer, 0);
        buyer.CashBalance = 1_000m;
        context.SaveChanges();
        var session = new UserSession();
        session.SignIn(buyer);
        var service = new TradingService(context, session);

        var result = service.PlaceOrder(asset.Id, OrderSide.Buy, OrderType.Market, 1);

        Assert.False(result.Success);
        Assert.Contains("не исполнена", result.Message);
        var order = context.ExchangeOrders.Single();
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(0m, order.ExecutedQuantity);
    }

    [Fact]
    public void AvailableQuantity_FractionalTransactions_IsSummedExactly()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = CreateContext(connection);
        var user = AuthenticationServiceTests.CreateUser("alice");
        var asset = new Asset { Ticker = "FUND", Name = "Паевой фонд", CurrentPrice = 100m };
        context.Users.Add(user);
        context.Assets.Add(asset);
        context.Transactions.AddRange(
            new InvestmentTransaction
            {
                User = user,
                Asset = asset,
                Type = TransactionType.Buy,
                Quantity = 0.1m,
                Price = 100m,
                Date = DateTime.Today
            },
            new InvestmentTransaction
            {
                User = user,
                Asset = asset,
                Type = TransactionType.Buy,
                Quantity = 0.2m,
                Price = 100m,
                Date = DateTime.Today
            });
        context.SaveChanges();

        Assert.Equal(0.3m, context.GetAvailableQuantity(user.Id, asset.Id));
    }

    [Fact]
    public void PlaceOrder_QuantityWithExcessPrecision_IsRejected()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        using var context = CreateContext(connection);
        var seller = AuthenticationServiceTests.CreateUser("seller");
        var asset = SeedAsset(context, seller, 5);
        var session = new UserSession();
        session.SignIn(seller);
        var service = new TradingService(context, session);

        var result = service.PlaceOrder(asset.Id, OrderSide.Sell, OrderType.Limit, 0.1234567m, 100m);

        Assert.False(result.Success);
        Assert.Empty(context.ExchangeOrders);
    }

    private static InvestmentDbContext CreateContext(Microsoft.Data.Sqlite.SqliteConnection connection)
    {
        var context = AuthenticationServiceTests.CreateContext(connection);
        context.Database.EnsureCreated();
        return context;
    }

    private static Asset SeedAsset(InvestmentDbContext context, User owner, decimal quantity)
    {
        var asset = new Asset { Ticker = "SBER", Name = "Сбербанк", CurrentPrice = 100 };
        context.Users.Add(owner);
        context.Assets.Add(asset);
        if (quantity > 0)
        {
            context.Transactions.Add(new InvestmentTransaction
            {
                User = owner,
                Asset = asset,
                Type = TransactionType.Buy,
                Quantity = quantity,
                Price = 90,
                Date = DateTime.Today
            });
        }
        context.SaveChanges();
        return asset;
    }
}
