// Назначение: Рассчитывает позиции и финансовые показатели инвестиционного портфеля.
using InvestmentPortfolio.Models;

namespace InvestmentPortfolio.Services;

public static class PortfolioCalculator
{
    public static IReadOnlyList<PortfolioPosition> Calculate(IEnumerable<Asset> assets)
    {
        var positions = new List<PortfolioPosition>();

        foreach (var asset in assets)
        {
            var purchases = asset.Transactions.Where(transaction => transaction.Type == TransactionType.Buy).ToList();
            var sales = asset.Transactions.Where(transaction => transaction.Type == TransactionType.Sell).ToList();
            var purchasedQuantity = purchases.Sum(transaction => transaction.Quantity);
            var soldQuantity = sales.Sum(transaction => transaction.Quantity);
            var quantity = purchasedQuantity - soldQuantity;

            // Скрываем активы без покупок; нулевой остаток после продажи сохраняем для показа результата сделок.
            if (quantity <= 0 && purchases.Count == 0)
            {
                continue;
            }

            var purchaseAmount = purchases.Sum(transaction => transaction.Quantity * transaction.Price + transaction.Commission);
            var saleAmount = sales.Sum(transaction => transaction.Quantity * transaction.Price - transaction.Commission);
            var marketValue = quantity * asset.CurrentPrice;
            var averagePrice = purchasedQuantity == 0 ? 0 : purchaseAmount / purchasedQuantity;
            // Сводный результат складывает текущую стоимость остатка с уже полученной выручкой от продаж.
            var financialResult = marketValue + saleAmount - purchaseAmount;

            positions.Add(new PortfolioPosition
            {
                AssetId = asset.Id,
                Ticker = asset.Ticker,
                Name = asset.Name,
                Quantity = quantity,
                AveragePrice = averagePrice,
                CurrentPrice = asset.CurrentPrice,
                MarketValue = marketValue,
                FinancialResult = financialResult,
                ReturnPercent = purchaseAmount == 0 ? 0 : financialResult / purchaseAmount * 100
            });
        }

        var totalValue = positions.Sum(position => position.MarketValue);
        foreach (var position in positions)
        {
            position.AllocationPercent = totalValue == 0 ? 0 : position.MarketValue / totalValue * 100;
        }

        return positions
            .OrderByDescending(position => position.MarketValue)
            .ThenBy(position => position.Ticker)
            .ToList();
    }
}
