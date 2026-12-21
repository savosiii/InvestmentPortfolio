// Назначение: Описывает модель данных «Asset» приложения.
namespace InvestmentPortfolio.Models;

public class Asset
{
    public int Id { get; set; }

    public string Ticker { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public AssetType Type { get; set; }

    public string Currency { get; set; } = "RUB";

    public decimal CurrentPrice { get; set; }

    public string TypeName => Type.ToDisplayName();

    public List<InvestmentTransaction> Transactions { get; set; } = [];

    public override string ToString() => Ticker;
}
