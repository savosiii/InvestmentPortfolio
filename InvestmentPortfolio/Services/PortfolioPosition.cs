namespace InvestmentPortfolio.Services;

public class PortfolioPosition
{
    public required string Ticker { get; init; }

    public required string Name { get; init; }

    public decimal Quantity { get; init; }

    public decimal AveragePrice { get; init; }

    public decimal CurrentPrice { get; init; }

    public decimal MarketValue { get; init; }

    public decimal FinancialResult { get; init; }

    public decimal ReturnPercent { get; init; }

    public decimal AllocationPercent { get; set; }

    public double AllocationWidth => (double)AllocationPercent * 2.4;
}
