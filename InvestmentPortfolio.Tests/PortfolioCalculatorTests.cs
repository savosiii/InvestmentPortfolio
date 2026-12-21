// Назначение: Содержит настройки и метаданные «PortfolioCalculatorTests».
using InvestmentPortfolio.Models;
using InvestmentPortfolio.Services;
using Xunit;

namespace InvestmentPortfolio.Tests;

public class PortfolioCalculatorTests
{
    [Fact]
    public void Calculate_AssetWithoutTransactions_ReturnsNoPositions()
    {
        var asset = CreateAsset("SBER", 120m);

        var positions = PortfolioCalculator.Calculate([asset]);

        Assert.Empty(positions);
    }

    [Fact]
    public void Calculate_BuyTransaction_ComputesPositionAndFinancialResult()
    {
        var asset = CreateAsset("SBER", 120m, Buy(10, 100m, 5m));

        var position = Assert.Single(PortfolioCalculator.Calculate([asset]));

        Assert.Equal(10m, position.Quantity);
        Assert.Equal(100.5m, position.AveragePrice);
        Assert.Equal(1200m, position.MarketValue);
        Assert.Equal(195m, position.FinancialResult);
        Assert.Equal(19.402985m, Math.Round(position.ReturnPercent, 6));
        Assert.Equal(100m, position.AllocationPercent);
    }

    [Fact]
    public void Calculate_BuyAndSell_IncludesRealizedAndUnrealizedProfit()
    {
        var asset = CreateAsset("LKOH", 120m, Buy(10, 100m), Sell(4, 130m));

        var position = Assert.Single(PortfolioCalculator.Calculate([asset]));

        Assert.Equal(6m, position.Quantity);
        Assert.Equal(720m, position.MarketValue);
        Assert.Equal(240m, position.FinancialResult);
        Assert.Equal(24m, position.ReturnPercent);
    }

    [Fact]
    public void Calculate_ClosedPosition_PreservesRealizedResult()
    {
        var asset = CreateAsset("YDEX", 60m, Buy(2, 50m), Sell(2, 70m));

        var position = Assert.Single(PortfolioCalculator.Calculate([asset]));

        Assert.Equal(0m, position.Quantity);
        Assert.Equal(0m, position.MarketValue);
        Assert.Equal(40m, position.FinancialResult);
        Assert.Equal(40m, position.ReturnPercent);
    }

    [Fact]
    public void Calculate_MultipleAssets_ComputesAllocationPercent()
    {
        var first = CreateAsset("AAA", 100m, Buy(1, 100m));
        var second = CreateAsset("BBB", 300m, Buy(1, 300m));

        var positions = PortfolioCalculator.Calculate([first, second]);

        Assert.Equal(2, positions.Count);
        Assert.Equal(75m, positions[0].AllocationPercent);
        Assert.Equal(25m, positions[1].AllocationPercent);
        Assert.Equal(100m, positions.Sum(position => position.AllocationPercent));
    }

    private static Asset CreateAsset(string ticker, decimal currentPrice, params InvestmentTransaction[] transactions)
    {
        var asset = new Asset
        {
            Ticker = ticker,
            Name = ticker,
            CurrentPrice = currentPrice
        };
        asset.Transactions.AddRange(transactions);
        return asset;
    }

    private static InvestmentTransaction Buy(decimal quantity, decimal price, decimal commission = 0) =>
        CreateTransaction(TransactionType.Buy, quantity, price, commission);

    private static InvestmentTransaction Sell(decimal quantity, decimal price, decimal commission = 0) =>
        CreateTransaction(TransactionType.Sell, quantity, price, commission);

    private static InvestmentTransaction CreateTransaction(
        TransactionType type,
        decimal quantity,
        decimal price,
        decimal commission) => new()
    {
        Type = type,
        Quantity = quantity,
        Price = price,
        Commission = commission
    };
}
