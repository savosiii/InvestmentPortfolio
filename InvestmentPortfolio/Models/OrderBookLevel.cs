// Назначение: Описывает модель данных «OrderBookLevel» приложения.
namespace InvestmentPortfolio.Models;

public class OrderBookLevel
{
    public decimal Price { get; set; }

    public decimal Quantity { get; set; }

    public int OrderCount { get; set; }
}
