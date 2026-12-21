// Назначение: Обрабатывает биржевые заявки и сделки.
using System.Data;
using InvestmentPortfolio.Data;
using InvestmentPortfolio.Models;
using Microsoft.EntityFrameworkCore;

namespace InvestmentPortfolio.Services;

public class TradingService(InvestmentDbContext context, UserSession session) : ITradingService
{
    public ServiceResult PlaceOrder(
        int assetId,
        OrderSide side,
        OrderType type,
        decimal quantity,
        decimal? limitPrice = null)
    {
        if (session.CurrentUser is null)
        {
            return ServiceResult.Error("Необходимо войти в аккаунт.");
        }

        if (!DecimalInput.IsValidPositiveAmount(quantity))
        {
            return ServiceResult.Error(
                "Количество должно быть положительным числом не более чем с 6 знаками после запятой и в допустимом диапазоне.");
        }

        if (type == OrderType.Limit
            && (!limitPrice.HasValue || !DecimalInput.IsValidPositiveAmount(limitPrice.Value)))
        {
            return ServiceResult.Error(
                "Цена лимитной заявки должна быть положительным числом не более чем с 6 знаками после запятой и в допустимом диапазоне.");
        }

        // Сериализуем проверку остатков и создание заявки, чтобы параллельные заявки не потратили один резерв дважды.
        using var databaseTransaction = context.Database.BeginTransaction(IsolationLevel.Serializable);
        var userId = session.CurrentUser.Id;
        var user = context.Users.SingleOrDefault(item => item.Id == userId && !item.IsBlocked);
        var asset = context.Assets.SingleOrDefault(item => item.Id == assetId);
        if (user is null || asset is null)
        {
            return ServiceResult.Error("Аккаунт или выбранный актив недоступен.");
        }

        if (side == OrderSide.Sell)
        {
            var available = context.GetTradableQuantity(userId, assetId);
            if (quantity > available)
            {
                return ServiceResult.Error($"Недостаточно актива с учётом других заявок. Доступно: {available:0.######}.");
            }
        }
        else if (type == OrderType.Limit)
        {
            var value = quantity * limitPrice!.Value;
            var required = value + ExchangeRules.CalculateCommission(value);
            var available = context.GetAvailableCash(userId);
            if (required > available)
            {
                return ServiceResult.Error($"Недостаточно средств с учётом резерва и комиссии. Доступно: {available:N2} ₽.");
            }
        }
        else if (context.GetAvailableCash(userId) <= 0)
        {
            return ServiceResult.Error("На брокерском счёте нет доступных средств.");
        }

        var order = new ExchangeOrder
        {
            UserId = userId,
            AssetId = assetId,
            Side = side,
            Type = type,
            Quantity = quantity,
            RemainingQuantity = quantity,
            LimitPrice = type == OrderType.Limit ? limitPrice : null,
            CreatedAt = DateTime.Now
        };
        context.ExchangeOrders.Add(order);

        try
        {
            context.SaveChanges();
            MatchOrder(order, asset);
            context.SaveChanges();
            databaseTransaction.Commit();
            return BuildResult(order);
        }
        catch (DbUpdateException)
        {
            databaseTransaction.Rollback();
            context.ChangeTracker.Clear();
            return ServiceResult.Error("Не удалось разместить заявку. Обновите стакан и попробуйте ещё раз.");
        }
    }

    public ServiceResult CancelOrder(int orderId)
    {
        if (session.CurrentUser is null)
        {
            return ServiceResult.Error("Необходимо войти в аккаунт.");
        }

        using var databaseTransaction = context.Database.BeginTransaction(IsolationLevel.Serializable);
        var order = context.ExchangeOrders.SingleOrDefault(item =>
            item.Id == orderId && item.UserId == session.CurrentUser.Id);
        if (order is null)
        {
            return ServiceResult.Error("Заявка не найдена.");
        }

        if (!order.IsActive)
        {
            return ServiceResult.Error("Исполненную или отменённую заявку нельзя отменить.");
        }

        order.Status = OrderStatus.Cancelled;
        try
        {
            context.SaveChanges();
            databaseTransaction.Commit();
            return ServiceResult.Ok($"Заявка №{order.Id} отменена. Зарезервированные средства снова доступны.");
        }
        catch (DbUpdateException)
        {
            databaseTransaction.Rollback();
            context.ChangeTracker.Clear();
            return ServiceResult.Error("Не удалось отменить заявку. Обновите данные и попробуйте ещё раз.");
        }
    }

    private void MatchOrder(ExchangeOrder incomingOrder, Asset asset)
    {
        while (incomingOrder.RemainingQuantity > 0)
        {
            var oppositeSide = incomingOrder.Side == OrderSide.Buy ? OrderSide.Sell : OrderSide.Buy;
            var candidates = context.ExchangeOrders
                .Where(order => order.AssetId == incomingOrder.AssetId
                    && order.Side == oppositeSide
                    && order.Type == OrderType.Limit
                    && order.RemainingQuantity > 0
                    && (order.Status == OrderStatus.Open || order.Status == OrderStatus.PartiallyFilled)
                    && order.UserId != incomingOrder.UserId
                    && !order.User.IsBlocked)
                .ToList()
                .Where(order => IsPriceCompatible(incomingOrder, order))
                // Сначала лучшая цена, затем время размещения и ID для стабильного приоритета исполнения.
                .OrderBy(order => oppositeSide == OrderSide.Buy ? -order.LimitPrice : order.LimitPrice)
                .ThenBy(order => order.CreatedAt)
                .ThenBy(order => order.Id)
                .ToList();

            var matched = false;
            foreach (var restingOrder in candidates)
            {
                // Сделка проходит по цене уже стоявшей в стакане заявки; при равной цене раньше исполняется старая.
                var price = restingOrder.LimitPrice!.Value;
                var buyOrder = incomingOrder.Side == OrderSide.Buy ? incomingOrder : restingOrder;
                var sellOrder = incomingOrder.Side == OrderSide.Sell ? incomingOrder : restingOrder;
                var quantity = decimal.Min(incomingOrder.RemainingQuantity, restingOrder.RemainingQuantity);
                var availableCash = context.GetAvailableCash(buyOrder.UserId, buyOrder.Id);
                quantity = LimitBuyQuantityByAvailableCash(buyOrder, price, quantity, availableCash);
                if (quantity <= 0
                    || context.GetTradableQuantity(sellOrder.UserId, asset.Id, sellOrder.Id) < quantity)
                {
                    continue;
                }

                var value = quantity * price;
                var buyerCommission = GetIncrementalCommission(buyOrder, value);
                var sellerCommission = GetIncrementalCommission(sellOrder, value);

                ExecuteTrade(incomingOrder, restingOrder, buyOrder, sellOrder, asset,
                    quantity, price, buyerCommission, sellerCommission);
                context.SaveChanges();
                matched = true;
                break;
            }

            if (!matched)
            {
                break;
            }
        }

        if (incomingOrder.RemainingQuantity == 0)
        {
            incomingOrder.Status = OrderStatus.Filled;
        }
        else if (incomingOrder.Type == OrderType.Market)
        {
            incomingOrder.Status = OrderStatus.Cancelled;
        }
        else
        {
            incomingOrder.Status = incomingOrder.ExecutedQuantity > 0
                ? OrderStatus.PartiallyFilled
                : OrderStatus.Open;
        }
    }

    private static bool IsPriceCompatible(ExchangeOrder incomingOrder, ExchangeOrder restingOrder)
    {
        if (incomingOrder.Type == OrderType.Market)
        {
            return true;
        }

        return incomingOrder.Side == OrderSide.Buy
            ? restingOrder.LimitPrice <= incomingOrder.LimitPrice
            : restingOrder.LimitPrice >= incomingOrder.LimitPrice;
    }

    private void ExecuteTrade(
        ExchangeOrder incomingOrder,
        ExchangeOrder restingOrder,
        ExchangeOrder buyOrder,
        ExchangeOrder sellOrder,
        Asset asset,
        decimal quantity,
        decimal price,
        decimal buyerCommission,
        decimal sellerCommission)
    {
        var value = quantity * price;
        var buyer = context.Users.Single(user => user.Id == buyOrder.UserId);
        var seller = context.Users.Single(user => user.Id == sellOrder.UserId);
        buyer.CashBalance -= value + buyerCommission;
        seller.CashBalance += value - sellerCommission;

        buyOrder.ExecutedValue += value;
        buyOrder.CommissionPaid += buyerCommission;
        sellOrder.ExecutedValue += value;
        sellOrder.CommissionPaid += sellerCommission;
        incomingOrder.RemainingQuantity -= quantity;
        restingOrder.RemainingQuantity -= quantity;
        restingOrder.Status = restingOrder.RemainingQuantity == 0
            ? OrderStatus.Filled
            : OrderStatus.PartiallyFilled;
        incomingOrder.Status = incomingOrder.RemainingQuantity == 0
            ? OrderStatus.Filled
            : OrderStatus.PartiallyFilled;
        asset.CurrentPrice = price;

        var tradeGroupId = Guid.NewGuid();
        var tradeDate = DateTime.Now;
        context.Transactions.AddRange(
            new InvestmentTransaction
            {
                UserId = buyer.Id,
                CounterpartyUserId = seller.Id,
                AssetId = asset.Id,
                OrderId = buyOrder.Id,
                Type = TransactionType.Buy,
                Date = tradeDate,
                Quantity = quantity,
                Price = price,
                Commission = buyerCommission,
                TradeGroupId = tradeGroupId
            },
            new InvestmentTransaction
            {
                UserId = seller.Id,
                CounterpartyUserId = buyer.Id,
                AssetId = asset.Id,
                OrderId = sellOrder.Id,
                Type = TransactionType.Sell,
                Date = tradeDate,
                Quantity = quantity,
                Price = price,
                Commission = sellerCommission,
                TradeGroupId = tradeGroupId
            });
    }

    private static decimal GetIncrementalCommission(ExchangeOrder order, decimal value) =>
        // Комиссия считается от общего оборота заявки, поэтому берём разницу с уже начисленной суммой.
        ExchangeRules.CalculateCommission(order.ExecutedValue + value) - order.CommissionPaid;

    private static decimal LimitBuyQuantityByAvailableCash(
        ExchangeOrder buyOrder,
        decimal price,
        decimal requestedQuantity,
        decimal availableCash)
    {
        if (requestedQuantity <= 0 || availableCash <= 0)
        {
            return 0;
        }

        decimal GetTotalCost(decimal quantity)
        {
            var value = quantity * price;
            return value + GetIncrementalCommission(buyOrder, value);
        }

        if (GetTotalCost(requestedQuantity) <= availableCash)
        {
            return requestedQuantity;
        }

        // Ищем максимум в целых миллионных долях: это точность количества, проверяемая при вводе заявки.
        var low = 0L;
        var high = decimal.ToInt64(decimal.Truncate(requestedQuantity * 1_000_000m));
        while (low < high)
        {
            var middle = low + (high - low + 1) / 2;
            var quantity = middle / 1_000_000m;
            if (GetTotalCost(quantity) <= availableCash)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low / 1_000_000m;
    }

    private static ServiceResult BuildResult(ExchangeOrder order)
    {
        var executed = order.ExecutedQuantity;
        if (order.Status == OrderStatus.Filled)
        {
            return ServiceResult.Ok($"Заявка №{order.Id} исполнена полностью: {executed:0.######} по средней цене {order.AveragePrice:N2} ₽. Комиссия: {order.CommissionPaid:N2} ₽.");
        }

        if (order.Status == OrderStatus.PartiallyFilled)
        {
            return ServiceResult.Ok($"Исполнено {executed:0.######} из {order.Quantity:0.######}. Остаток {order.RemainingQuantity:0.######} размещён в стакане.");
        }

        if (order.Status == OrderStatus.Open)
        {
            return ServiceResult.Ok($"Лимитная заявка №{order.Id} размещена в стакане.");
        }

        if (executed > 0)
        {
            return ServiceResult.Ok(
                $"Исполнено {executed:0.######}; остаток отменён из-за отсутствия доступной ликвидности.");
        }

        return ServiceResult.Error(
            "Рыночная заявка не исполнена: подходящих встречных заявок или достаточно доступных средств сейчас нет.");
    }
}
