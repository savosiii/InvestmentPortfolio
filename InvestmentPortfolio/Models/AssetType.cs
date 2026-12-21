// Назначение: Описывает модель данных «AssetType» приложения.
namespace InvestmentPortfolio.Models;

public enum AssetType
{
    Stock,
    Bond,
    Fund,
    Currency,
    Cryptocurrency,
    Other
}

public static class AssetTypeExtensions
{
    public static string ToDisplayName(this AssetType type) => type switch
    {
        AssetType.Stock => "Акция",
        AssetType.Bond => "Облигация",
        AssetType.Fund => "Фонд",
        AssetType.Currency => "Валюта",
        AssetType.Cryptocurrency => "Криптовалюта",
        _ => "Другое"
    };
}
