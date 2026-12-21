// Назначение: Описывает модель данных «TradingAssetItem» приложения.
namespace InvestmentPortfolio.Models;

public class TradingAssetItem
{
    public int AssetId { get; set; }

    public string Ticker { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public decimal AvailableQuantity { get; set; }

    public decimal CurrentPrice { get; set; }
}
